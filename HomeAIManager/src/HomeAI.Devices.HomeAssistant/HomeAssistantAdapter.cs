using System.Runtime.CompilerServices;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.HomeAssistant.Configuration;
using HomeAI.Devices.HomeAssistant.Mapping;
using HomeAI.Devices.HomeAssistant.Protocol;
using HomeAI.Devices.Models;
using HomeAI.Shared.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeAI.Devices.HomeAssistant;

/// <summary>
/// Home Assistant 适配器。当前实现 REST 发现/读取/控制，状态流采用轮询；
/// 后续 F3-06 升级为 WebSocket 订阅时保持 <see cref="IDeviceAdapter"/> 契约不变。
/// </summary>
public sealed class HomeAssistantAdapter : IDeviceAdapter
{
    public const string Key = "homeassistant";
    public const string HttpClientName = HaRestClient.HttpClientName;

    private readonly HaRestClient _restClient;
    private readonly HaWebSocketClient _webSocketClient;
    private readonly HaEntityMapper _entityMapper;
    private readonly HaCommandMapper _commandMapper;
    private readonly IOptions<HomeAssistantOptions> _options;
    private readonly IHaTokenProvider _tokenProvider;
    private readonly ILogger<HomeAssistantAdapter> _logger;

    public HomeAssistantAdapter(
        HaRestClient restClient,
        HaWebSocketClient webSocketClient,
        HaEntityMapper entityMapper,
        HaCommandMapper commandMapper,
        IOptions<HomeAssistantOptions> options,
        IHaTokenProvider tokenProvider,
        ILogger<HomeAssistantAdapter> logger)
    {
        _restClient = restClient;
        _webSocketClient = webSocketClient;
        _entityMapper = entityMapper;
        _commandMapper = commandMapper;
        _options = options;
        _tokenProvider = tokenProvider;
        _logger = logger;
    }

    public string AdapterKey => Key;

    public async Task<AdapterHealth> CheckHealthAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured(out var reason))
        {
            return AdapterHealth.NotConfigured(Key, reason);
        }

        try
        {
            var status = await _restClient.GetStatusAsync(cancellationToken);
            return AdapterHealth.Healthy(Key, status.Message);
        }
        catch (HomeAssistantException ex)
        {
            _logger.LogWarning(ex, "Home Assistant 健康检查失败");
            return AdapterHealth.Unavailable(Key, ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Home Assistant 健康检查出现未预期异常");
            return AdapterHealth.Unavailable(Key, "无法连接 Home Assistant");
        }
    }

    public async Task<IReadOnlyList<DeviceDescriptor>> DiscoverAsync(CancellationToken cancellationToken)
    {
        if (!_options.Value.Enabled)
        {
            _logger.LogInformation("跳过 Home Assistant 设备发现：适配器未启用");
            return [];
        }

        if (string.IsNullOrWhiteSpace(_tokenProvider.GetToken()))
        {
            throw new HomeAssistantException(
                ErrorCodes.DeviceAdapterUnauthorized,
                $"未设置环境变量 {_options.Value.TokenEnvVar}",
                401);
        }

        var states = await _restClient.GetStatesAsync(cancellationToken);
        var devices = new List<DeviceDescriptor>(states.Count);

        foreach (var state in states)
        {
            if (!_entityMapper.TryMap(state, out var descriptor))
            {
                continue;
            }

            if (_options.Value.EntityOverrides.TryGetValue(state.EntityId, out var entityOverride))
            {
                if (entityOverride.Hidden)
                {
                    continue;
                }

                var attributes = descriptor.Attributes is null
                    ? new Dictionary<string, string>()
                    : new Dictionary<string, string>(descriptor.Attributes);

                if (!string.IsNullOrWhiteSpace(entityOverride.Room))
                {
                    attributes["room"] = entityOverride.Room;
                }

                descriptor = descriptor with { Attributes = attributes };
            }

            devices.Add(descriptor);
        }

        return devices;
    }

    public async Task<AdapterStateSnapshot> GetStateAsync(
        string externalId,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured(out var reason))
        {
            throw new HomeAssistantException(ErrorCodes.DeviceAdapterError, reason);
        }

        var state = await _restClient.GetStateAsync(externalId, cancellationToken);
        if (!_entityMapper.TryMapState(state, out var snapshot))
        {
            throw new HomeAssistantException(
                ErrorCodes.DeviceAdapterError,
                $"不支持或无法映射的实体：{externalId}");
        }

        return snapshot;
    }

    public async Task<AdapterCommandResult> ExecuteAsync(
        AdapterCommand command,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured(out var reason))
        {
            return AdapterCommandResult.Fail(ErrorCodes.DeviceAdapterError, reason);
        }

        if (!_commandMapper.TryMap(command, out var call, out var error))
        {
            return AdapterCommandResult.Fail(
                ErrorCodes.DeviceAdapterInvalidCommand,
                error ?? "不支持的命令");
        }

        try
        {
            await _restClient.CallServiceAsync(call, command.CommandId, cancellationToken);
            return AdapterCommandResult.Ok();
        }
        catch (HomeAssistantException ex)
        {
            _logger.LogWarning(
                ex,
                "Home Assistant 命令失败 {EntityId} {Capability} {Action}",
                command.ExternalId,
                command.Capability,
                command.Action);

            return AdapterCommandResult.Fail(ex.Code, ex.Message, ex.Retryable);
        }
    }

    public async IAsyncEnumerable<AdapterEvent> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!IsConfigured(out var reason))
        {
            _logger.LogInformation("Home Assistant 状态监听未启动：{Reason}", reason);
            yield break;
        }

        var pollInterval = TimeSpan.FromSeconds(Math.Max(1, _options.Value.PollIntervalSeconds));
        var fingerprints = new Dictionary<string, string>(StringComparer.Ordinal);

        if (_options.Value.UseWebSocket)
        {
            await foreach (var state in _webSocketClient.WatchStateChangesAsync(cancellationToken))
            {
                if (_entityMapper.TryMapState(state, out var snapshot))
                {
                    yield return new AdapterEvent(state.EntityId, snapshot);
                }
            }

            yield break;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            IReadOnlyList<HaStateDto> states = [];

            try
            {
                states = await _restClient.GetStatesAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                yield break;
            }
            catch (HomeAssistantException ex)
            {
                _logger.LogWarning(ex, "Home Assistant 状态轮询失败，将按间隔重试");
            }

            foreach (var state in states)
            {
                if (!_entityMapper.TryMapState(state, out var snapshot))
                {
                    continue;
                }

                var fingerprint = string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"{state.State}|{state.LastUpdated?.ToUnixTimeMilliseconds()}|{state.Attributes?.Count}");

                if (fingerprints.TryGetValue(state.EntityId, out var previous) && previous == fingerprint)
                {
                    continue;
                }

                fingerprints[state.EntityId] = fingerprint;
                yield return new AdapterEvent(state.EntityId, snapshot);
            }

            try
            {
                await Task.Delay(pollInterval, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                yield break;
            }
        }
    }

    private bool IsConfigured(out string reason)
    {
        var options = _options.Value;

        if (!options.Enabled)
        {
            reason = "适配器未启用（Adapters:HomeAssistant:Enabled=false）";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_tokenProvider.GetToken()))
        {
            reason = $"未设置环境变量 {options.TokenEnvVar}";
            return false;
        }

        reason = string.Empty;
        return true;
    }
}
