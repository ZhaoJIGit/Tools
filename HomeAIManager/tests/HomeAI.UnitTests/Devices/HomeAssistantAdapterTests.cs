using System.Net;
using System.Text;
using HomeAI.Devices.HomeAssistant;
using HomeAI.Devices.HomeAssistant.Configuration;
using HomeAI.Devices.HomeAssistant.Mapping;
using HomeAI.Devices.HomeAssistant.Protocol;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HomeAI.UnitTests.Devices;

public sealed class HomeAssistantAdapterTests
{
    [Fact]
    public async Task Disabled_adapter_is_not_configured_and_makes_no_request()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("禁用状态下不应发起请求"));

        var adapter = CreateAdapter(handler, enabled: false);

        var health = await adapter.CheckHealthAsync(ct);

        Assert.Equal(AdapterHealthStatus.NotConfigured, health.Status);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Missing_token_is_not_configured()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("缺少令牌时不应发起请求"));

        var adapter = CreateAdapter(handler, enabled: true, token: null);

        var health = await adapter.CheckHealthAsync(ct);

        Assert.Equal(AdapterHealthStatus.NotConfigured, health.Status);
        Assert.Contains("HA_TOKEN", health.Message, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Healthy_response_sends_bearer_token_to_api_root()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = JsonHandler(HttpStatusCode.OK, """{"message":"API running."}""");

        var adapter = CreateAdapter(handler, token: "test-token");

        var health = await adapter.CheckHealthAsync(ct);

        Assert.Equal(AdapterHealthStatus.Healthy, health.Status);
        Assert.Equal("API running.", health.Message);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("/api/", request.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal("test-token", request.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task Unauthorized_response_is_reported_as_unavailable()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = JsonHandler(HttpStatusCode.Unauthorized, """{"message":"unauthorized"}""");

        var adapter = CreateAdapter(handler);

        var health = await adapter.CheckHealthAsync(ct);

        Assert.Equal(AdapterHealthStatus.Unavailable, health.Status);
        Assert.Contains("鉴权", health.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Timeout_is_reported_as_unavailable()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new TaskCanceledException("timeout"));

        var adapter = CreateAdapter(handler);
        var health = await adapter.CheckHealthAsync(ct);

        Assert.Equal(AdapterHealthStatus.Unavailable, health.Status);
        Assert.Contains("超时", health.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Discover_parses_snake_case_state_payload()
    {
        var ct = TestContext.Current.CancellationToken;
        const string payload = """
            [
              {
                "entity_id": "light.kitchen",
                "state": "on",
                "attributes": { "friendly_name": "厨房灯", "brightness": 255 },
                "last_updated": "2026-01-01T00:00:00+00:00"
              },
              {
                "entity_id": "automation.morning",
                "state": "on",
                "attributes": {},
                "last_updated": "2026-01-01T00:00:00+00:00"
              }
            ]
            """;

        var adapter = CreateAdapter(JsonHandler(HttpStatusCode.OK, payload));

        var devices = await adapter.DiscoverAsync(ct);

        var device = Assert.Single(devices);
        Assert.Equal("light.kitchen", device.ExternalId);
        Assert.Equal("厨房灯", device.Name);
        Assert.Equal(DeviceType.Light, device.DeviceType);
    }

    [Fact]
    public async Task Execute_posts_service_call_with_entity_and_parameters()
    {
        var ct = TestContext.Current.CancellationToken;
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async (request, token) =>
        {
            capturedBody = await request.Content!.ReadAsStringAsync(token);
            return JsonResponse(HttpStatusCode.OK, "{}");
        });

        var adapter = CreateAdapter(handler);
        var command = new AdapterCommand(
            "light.kitchen",
            Guid.NewGuid(),
            Capability.Brightness,
            "set",
            new Dictionary<string, object?> { ["value"] = 40 });

        var result = await adapter.ExecuteAsync(command, ct);

        Assert.True(result.Success);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/services/light/turn_on", request.RequestUri!.AbsolutePath);
        Assert.Contains("\"entity_id\":\"light.kitchen\"", capturedBody, StringComparison.Ordinal);
        Assert.Contains("\"brightness_pct\":40", capturedBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Watch_yields_initial_state_and_stops_on_cancellation()
    {
        var ct = TestContext.Current.CancellationToken;
        const string payload = """
            [
              {
                "entity_id": "light.kitchen",
                "state": "on",
                "attributes": { "friendly_name": "厨房灯" },
                "last_updated": "2026-01-01T00:00:00+00:00"
              }
            ]
            """;

        var adapter = CreateAdapter(JsonHandler(HttpStatusCode.OK, payload));
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));

        var events = new List<AdapterEvent>();
        await foreach (var adapterEvent in adapter.WatchAsync(cts.Token))
        {
            events.Add(adapterEvent);
            break;
        }

        var first = Assert.Single(events);
        Assert.Equal("light.kitchen", first.ExternalId);
        Assert.Equal("on", first.Snapshot.Values[Capability.Power]);
    }

    [Fact]
    public void Options_validator_allows_invalid_url_when_disabled()
    {
        var validator = new HomeAssistantOptionsValidator();

        var result = validator.Validate(null, new HomeAssistantOptions
        {
            Enabled = false,
            BaseUrl = "not-a-url"
        });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Options_validator_rejects_invalid_configuration_when_enabled()
    {
        var validator = new HomeAssistantOptionsValidator();

        var result = validator.Validate(null, new HomeAssistantOptions
        {
            Enabled = true,
            BaseUrl = "ftp://homeassistant.local",
            TokenEnvVar = "",
            TimeoutSeconds = 0
        });

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Failures);
        Assert.Contains(result.Failures, failure => failure.Contains("BaseUrl", StringComparison.Ordinal));
        Assert.Contains(result.Failures, failure => failure.Contains("TokenEnvVar", StringComparison.Ordinal));
        Assert.Contains(result.Failures, failure => failure.Contains("TimeoutSeconds", StringComparison.Ordinal));
    }

    private static HomeAssistantAdapter CreateAdapter(
        StubHttpMessageHandler handler,
        bool enabled = true,
        string? token = "test-token")
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://ha.local:8123/")
        };

        var options = Options.Create(new HomeAssistantOptions
        {
            Enabled = enabled,
            BaseUrl = "http://ha.local:8123",
            TokenEnvVar = "HA_TOKEN",
            TimeoutSeconds = 5,
            PollIntervalSeconds = 1,
            UseWebSocket = false
        });

        var tokenProvider = new StaticHaTokenProvider(token);
        var restClient = new HaRestClient(
            new StaticHttpClientFactory(httpClient),
            tokenProvider,
            NullLogger<HaRestClient>.Instance);
        var webSocketClient = new HaWebSocketClient(
            options,
            tokenProvider,
            restClient,
            NullLogger<HaWebSocketClient>.Instance);

        return new HomeAssistantAdapter(
            restClient,
            webSocketClient,
            new HaEntityMapper(),
            new HaCommandMapper(),
            options,
            tokenProvider,
            NullLogger<HomeAssistantAdapter>.Instance);
    }

    private static StubHttpMessageHandler JsonHandler(HttpStatusCode status, string json)
        => new((_, _) => Task.FromResult(JsonResponse(status, json)));

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json)
        => new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StaticHaTokenProvider : IHaTokenProvider
    {
        private readonly string? _token;

        public StaticHaTokenProvider(string? token)
        {
            _token = token;
        }

        public string? GetToken() => _token;
    }
}
