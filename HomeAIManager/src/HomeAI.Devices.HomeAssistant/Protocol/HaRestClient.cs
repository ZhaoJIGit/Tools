using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Devices.HomeAssistant.Configuration;
using HomeAI.Shared.Results;
using Microsoft.Extensions.Logging;

namespace HomeAI.Devices.HomeAssistant.Protocol;

/// <summary>
/// Home Assistant REST 客户端。只负责 HTTP 细节，设备语义由映射器与适配器处理。
/// </summary>
public sealed class HaRestClient
{
    public const string HttpClientName = "homeassistant";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IHaTokenProvider _tokenProvider;
    private readonly ILogger<HaRestClient> _logger;

    public HaRestClient(
        IHttpClientFactory httpClientFactory,
        IHaTokenProvider tokenProvider,
        ILogger<HaRestClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _tokenProvider = tokenProvider;
        _logger = logger;
    }

    public async Task<HaStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, "api/", cancellationToken);
        return await ReadJsonAsync<HaStatusDto>(response, cancellationToken)
            ?? throw new HomeAssistantException(ErrorCodes.DeviceAdapterError, "Home Assistant 返回空响应");
    }

    public async Task<IReadOnlyList<HaStateDto>> GetStatesAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, "api/states", cancellationToken);
        return await ReadJsonAsync<List<HaStateDto>>(response, cancellationToken) ?? [];
    }

    public async Task<HaStateDto> GetStateAsync(string entityId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            HttpMethod.Get,
            $"api/states/{Uri.EscapeDataString(entityId)}",
            cancellationToken);

        return await ReadJsonAsync<HaStateDto>(response, cancellationToken)
            ?? throw new HomeAssistantException(ErrorCodes.DeviceNotFound, $"Home Assistant 未返回实体 {entityId}");
    }

    public async Task CallServiceAsync(
        HaServiceCall call,
        Guid commandId,
        CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object?>(call.Data)
        {
            ["entity_id"] = call.EntityId
        };

        using var request = CreateRequest(
            HttpMethod.Post,
            $"api/services/{call.Domain}/{call.Service}");
        request.Content = JsonContent.Create(body, options: JsonOptions);
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", commandId.ToString("N"));

        using var response = await SendAsync(request, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(method, path);
        return await SendAsync(request, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(HttpClientName);

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HomeAssistantException(
                ErrorCodes.DeviceCommandTimeout,
                "Home Assistant 请求超时",
                504,
                retryable: true);
        }
        catch (HttpRequestException ex)
        {
            throw new HomeAssistantException(
                ErrorCodes.DeviceAdapterError,
                "无法连接 Home Assistant",
                502,
                retryable: true,
                innerException: ex);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        var upstreamStatus = (int)response.StatusCode;
        var body = await ReadErrorSnippetAsync(response, cancellationToken);
        response.Dispose();

        var exception = upstreamStatus switch
        {
            401 or 403 => new HomeAssistantException(
                ErrorCodes.DeviceAdapterUnauthorized,
                "Home Assistant 鉴权失败，请检查长期访问令牌",
                502,
                retryable: false,
                upstreamStatus: upstreamStatus),
            404 => new HomeAssistantException(
                ErrorCodes.DeviceNotFound,
                $"Home Assistant 未找到目标资源：{request.RequestUri}",
                404,
                retryable: false,
                upstreamStatus: upstreamStatus),
            400 or 422 => new HomeAssistantException(
                ErrorCodes.DeviceAdapterInvalidCommand,
                $"Home Assistant 拒绝命令：{body}",
                502,
                retryable: false,
                upstreamStatus: upstreamStatus),
            429 => new HomeAssistantException(
                ErrorCodes.DeviceAdapterError,
                "Home Assistant 请求被限流",
                502,
                retryable: true,
                upstreamStatus: upstreamStatus),
            >= 500 => new HomeAssistantException(
                ErrorCodes.DeviceAdapterError,
                $"Home Assistant 服务异常（{upstreamStatus}）",
                502,
                retryable: true,
                upstreamStatus: upstreamStatus),
            _ => new HomeAssistantException(
                ErrorCodes.DeviceAdapterError,
                $"Home Assistant 返回 {upstreamStatus}：{body}",
                502,
                retryable: false,
                upstreamStatus: upstreamStatus)
        };

        _logger.LogWarning(
            "Home Assistant 请求失败 {Status} {Method} {Uri}",
            upstreamStatus,
            request.Method,
            request.RequestUri);

        throw exception;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var token = _tokenProvider.GetToken();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new HomeAssistantException(
                ErrorCodes.DeviceAdapterUnauthorized,
                "未配置 Home Assistant 访问令牌（环境变量）",
                401);
        }

        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static async Task<T?> ReadJsonAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
    }

    private static async Task<string> ReadErrorSnippetAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            return text.Length <= 300 ? text : text[..300];
        }
        catch (Exception)
        {
            return "(响应体不可读)";
        }
    }
}
