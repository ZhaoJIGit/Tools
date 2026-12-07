using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Devices.Virtual.Configuration;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;
using HomeAI.Shared.Time;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeAI.Devices.Virtual;

public sealed class VirtualDeviceAdapter : IDeviceAdapter
{
    public const string Key = "virtual";

    private readonly VirtualDeviceRuntime _runtime;
    private readonly IOptions<VirtualAdapterOptions> _options;
    private readonly IClock _clock;
    private readonly ILogger<VirtualDeviceAdapter> _logger;

    public VirtualDeviceAdapter(
        VirtualDeviceRuntime runtime,
        IOptions<VirtualAdapterOptions> options,
        IClock clock,
        ILogger<VirtualDeviceAdapter> logger)
    {
        _runtime = runtime;
        _options = options;
        _clock = clock;
        _logger = logger;
    }

    public string AdapterKey => Key;

    public Task<AdapterHealth> CheckHealthAsync(CancellationToken cancellationToken)
    {
        if (!_options.Value.Enabled)
        {
            return Task.FromResult(AdapterHealth.NotConfigured(Key, "虚拟适配器未启用"));
        }

        EnsureSeeded();
        return Task.FromResult(AdapterHealth.Healthy(Key, $"{_runtime.Devices.Count} 个虚拟设备"));
    }

    public Task<IReadOnlyList<DeviceDescriptor>> DiscoverAsync(CancellationToken cancellationToken)
    {
        if (!_options.Value.Enabled)
        {
            return Task.FromResult<IReadOnlyList<DeviceDescriptor>>([]);
        }

        EnsureSeeded();
        return Task.FromResult<IReadOnlyList<DeviceDescriptor>>(
            _runtime.Devices.Select(device => device.ToDescriptor(Key)).ToList());
    }

    public Task<AdapterStateSnapshot> GetStateAsync(
        string externalId,
        CancellationToken cancellationToken)
    {
        if (!_runtime.TryGet(externalId, out var device))
        {
            throw new InvalidOperationException($"虚拟设备不存在：{externalId}");
        }

        return Task.FromResult(device.ToSnapshot(_clock.UtcNow));
    }

    public async Task<AdapterCommandResult> ExecuteAsync(
        AdapterCommand command,
        CancellationToken cancellationToken)
    {
        if (!_options.Value.Enabled)
        {
            return AdapterCommandResult.Fail(ErrorCodes.DeviceAdapterError, "虚拟适配器未启用");
        }

        EnsureSeeded();

        if (!_runtime.TryGet(command.ExternalId, out var device))
        {
            return AdapterCommandResult.Fail(
                ErrorCodes.DeviceNotFound,
                $"虚拟设备不存在：{command.ExternalId}");
        }

        if (!device.Online)
        {
            return AdapterCommandResult.Fail(ErrorCodes.DeviceOffline, "虚拟设备离线");
        }

        var fault = _runtime.GetActiveFault(command.ExternalId);

        if (fault is not null)
        {
            switch (fault.Kind)
            {
                case VirtualFaultKind.Offline:
                    return AdapterCommandResult.Fail(ErrorCodes.DeviceOffline, "故障注入：设备离线", retryable: true);

                case VirtualFaultKind.Reject:
                    return AdapterCommandResult.Fail(
                        ErrorCodes.DeviceAdapterInvalidCommand,
                        "故障注入：设备拒绝命令");

                case VirtualFaultKind.Timeout:
                    await Task.Delay(TimeSpan.FromMilliseconds(120), cancellationToken);
                    return AdapterCommandResult.Fail(
                        ErrorCodes.DeviceCommandTimeout,
                        "故障注入：设备超时",
                        retryable: true);

                case VirtualFaultKind.Slow:
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(100, _options.Value.LatencyMs * 4)), cancellationToken);
                    break;
            }
        }

        var declared = device.Capabilities.FirstOrDefault(item => item.Capability == command.Capability);

        if (declared is null)
        {
            return AdapterCommandResult.Fail(
                ErrorCodes.DeviceCapabilityUnsupported,
                $"虚拟设备不支持能力 {command.Capability}");
        }

        if (!declared.Writable)
        {
            return AdapterCommandResult.Fail(
                ErrorCodes.DeviceCapabilityReadOnly,
                $"能力 {command.Capability} 为只读");
        }

        if (_options.Value.LatencyMs > 0)
        {
            await Task.Delay(_options.Value.LatencyMs, cancellationToken);
        }

        if (!Apply(device, command, out var error))
        {
            _logger.LogWarning(
                "虚拟设备命令无法应用 {ExternalId} {Capability} {Action}: {Error}",
                command.ExternalId,
                command.Capability,
                command.Action,
                error);

            return AdapterCommandResult.Fail(
                ErrorCodes.DeviceAdapterInvalidCommand,
                error ?? "虚拟设备无法执行命令");
        }

        _runtime.Publish(device);
        return AdapterCommandResult.Ok();
    }

    public async IAsyncEnumerable<AdapterEvent> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!_options.Value.Enabled)
        {
            yield break;
        }

        EnsureSeeded();

        foreach (var device in _runtime.Devices)
        {
            yield return new AdapterEvent(device.ExternalId, device.ToSnapshot(_clock.UtcNow));
        }

        await foreach (var adapterEvent in _runtime.Events.ReadAllAsync(cancellationToken))
        {
            yield return adapterEvent;
        }
    }

    private void EnsureSeeded()
    {
        if (_options.Value.SeedSampleHome)
        {
            _runtime.Seed(VirtualWorldSeeder.CreateSampleHome());
        }
    }

    private static bool Apply(VirtualDevice device, AdapterCommand command, out string? error)
    {
        error = null;
        var action = command.Action.Trim().ToLowerInvariant();

        switch (command.Capability)
        {
            case Capability.Power:
                return ApplyPower(device, action, command.Parameters, out error);

            case Capability.Brightness:
                if (!TryGetDouble(command.Parameters, out var brightness, "value", "brightness"))
                {
                    error = "缺少亮度值";
                    return false;
                }

                device.Values[Capability.Brightness] = (int)Math.Clamp(Math.Round(brightness), 1, 100);
                return true;

            case Capability.ColorTemperature:
                if (!TryGetDouble(command.Parameters, out var kelvin, "value", "kelvin", "color_temp_kelvin"))
                {
                    error = "缺少色温值";
                    return false;
                }

                device.Values[Capability.ColorTemperature] = (int)Math.Clamp(Math.Round(kelvin), 2200, 6500);
                return true;

            case Capability.Color:
                if (!TryGetColor(command.Parameters, out var color))
                {
                    error = "缺少颜色 h/s";
                    return false;
                }

                device.Values[Capability.Color] = color;
                return true;

            case Capability.TargetTemperature:
                if (!TryGetDouble(command.Parameters, out var target, "value", "temperature"))
                {
                    error = "缺少目标温度";
                    return false;
                }

                device.Values[Capability.TargetTemperature] = Math.Clamp(Math.Round(target, 1), 16, 32);
                return true;

            case Capability.HvacMode:
            case Capability.FanMode:
            case Capability.Playback:
            case Capability.LockState:
                if (!TryGetString(command.Parameters, action, out var text))
                {
                    error = "缺少字符串值";
                    return false;
                }

                device.Values[command.Capability] = command.Capability switch
                {
                    Capability.HvacMode => NormalizeHvacMode(text),
                    Capability.FanMode => NormalizeFanMode(text),
                    Capability.Playback => NormalizePlayback(text),
                    _ => NormalizeLockState(text)
                };
                return true;

            case Capability.Position:
                if (!TryGetDouble(command.Parameters, out var position, "value", "position"))
                {
                    error = "缺少位置值";
                    return false;
                }

                device.Values[Capability.Position] = (int)Math.Clamp(Math.Round(position), 0, 100);
                return true;

            case Capability.Volume:
                if (!TryGetDouble(command.Parameters, out var volume, "value", "volume"))
                {
                    error = "缺少音量值";
                    return false;
                }

                device.Values[Capability.Volume] = (int)Math.Clamp(Math.Round(volume), 0, 100);
                return true;

            default:
                error = $"虚拟适配器不支持能力 {command.Capability}";
                return false;
        }
    }

    private static bool ApplyPower(
        VirtualDevice device,
        string action,
        IReadOnlyDictionary<string, object?> parameters,
        out string? error)
    {
        error = null;
        string? value;

        if (action is "on" or "turn_on" or "open")
        {
            value = "on";
        }
        else if (action is "off" or "turn_off" or "close")
        {
            value = "off";
        }
        else if (!TryGetString(parameters, "value", out value))
        {
            error = "Power 动作必须为 on/off";
            return false;
        }

        value = value.Trim().ToLowerInvariant();
        if (value is not ("on" or "off"))
        {
            error = $"非法 Power 值：{value}";
            return false;
        }

        device.Values[Capability.Power] = value;
        return true;
    }

    private static bool TryGetDouble(
        IReadOnlyDictionary<string, object?> parameters,
        out double value,
        params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!parameters.TryGetValue(key, out var raw) || raw is null)
            {
                continue;
            }

            if (raw is JsonElement element)
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value))
                {
                    return true;
                }

                if (element.ValueKind == JsonValueKind.String
                    && double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    return true;
                }
            }
            else if (double.TryParse(
                Convert.ToString(raw, CultureInfo.InvariantCulture),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value))
            {
                return true;
            }
        }

        value = 0;
        return false;
    }

    private static bool TryGetString(
        IReadOnlyDictionary<string, object?> parameters,
        string fallback,
        out string value)
    {
        if (!parameters.TryGetValue("value", out var raw) || raw is null)
        {
            value = fallback;
            return true;
        }

        switch (raw)
        {
            case string text:
                value = text;
                return true;
            case JsonElement element when element.ValueKind == JsonValueKind.String:
                value = element.GetString() ?? fallback;
                return true;
            default:
                value = fallback;
                return true;
        }
    }

    private static bool TryGetColor(
        IReadOnlyDictionary<string, object?> parameters,
        out Dictionary<string, double> color)
    {
        color = new Dictionary<string, double>();

        if (TryGetDouble(parameters, out var hue, "h", "hue")
            && TryGetDouble(parameters, out var saturation, "s", "saturation"))
        {
            color = new Dictionary<string, double>
            {
                ["h"] = Math.Clamp(hue, 0, 360),
                ["s"] = Math.Clamp(saturation, 0, 100)
            };
            return true;
        }

        return false;
    }

    private static string NormalizeHvacMode(string value)
        => value.Trim().ToLowerInvariant() is var mode and ("off" or "heat" or "cool" or "auto" or "dry" or "fan_only")
            ? mode
            : "off";

    private static string NormalizeFanMode(string value)
        => value.Trim().ToLowerInvariant() is var mode and ("auto" or "low" or "medium" or "high")
            ? mode
            : "auto";

    private static string NormalizePlayback(string value)
        => value.Trim().ToLowerInvariant() is var mode and ("playing" or "paused" or "stopped" or "idle")
            ? mode
            : "idle";

    private static string NormalizeLockState(string value)
        => value.Trim().ToLowerInvariant() is "unlocked" or "unlock" ? "unlocked" : "locked";
}
