using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Api.Observability;

namespace HomeAI.IntegrationTests.Observability;

public sealed class ObservabilityTests : IClassFixture<TestWebAppFactory>
{
    private readonly HttpClient _client;

    public ObservabilityTests(TestWebAppFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Unknown_route_returns_problem_details_with_correlation_id()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.GetAsync("/api/does-not-exist", ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var correlationId = Assert.Single(
            response.Headers.GetValues(CorrelationIdMiddleware.HeaderName));

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("not_found", problem.GetProperty("code").GetString());
        Assert.Equal(correlationId, problem.GetProperty("correlationId").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task Incoming_correlation_id_is_echoed()
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/does-not-exist");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, "test-correlation-123");

        var response = await _client.SendAsync(request, ct);

        var correlationId = Assert.Single(
            response.Headers.GetValues(CorrelationIdMiddleware.HeaderName));
        Assert.Equal("test-correlation-123", correlationId);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("test-correlation-123", problem.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Invalid_correlation_id_is_replaced()
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/does-not-exist");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, new string('a', 100));

        var response = await _client.SendAsync(request, ct);

        var correlationId = Assert.Single(
            response.Headers.GetValues(CorrelationIdMiddleware.HeaderName));
        Assert.NotEqual(new string('a', 100), correlationId);
        Assert.Equal(32, correlationId.Length);
    }

    [Fact]
    public async Task Adapter_not_found_returns_problem_details()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.GetAsync("/api/adapters/missing/health", ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("not_found", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Health_endpoints_still_work()
    {
        var ct = TestContext.Current.CancellationToken;

        var live = await _client.GetAsync("/health/live", ct);
        var ready = await _client.GetAsync("/health/ready", ct);

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }
}
