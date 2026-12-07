using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Devices.Abstractions;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.TestSupport.Ai;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HomeAI.IntegrationTests.Scenarios;

/// <summary>AI 回复必须基于真实工具结果，而不是模型自述。</summary>
[Collection(ScenarioCollection.Name)]
public sealed class AiChatScenarioTests
{
    [Fact]
    public async Task Ai_reply_reports_real_tool_result_and_persists_invocation()
    {
        var ct = TestContext.Current.CancellationToken;

        using var factory = new TestWebAppFactory();
        var provider = new ScriptedChatModelProvider()
            .EnqueueToolCall(new ToolCall(
                "call_1",
                "ControlDevice",
                """{"deviceRef":"客厅主灯","capability":"Power","action":"on"}"""))
            .EnqueueText("已打开客厅主灯，实际状态为 on。");

        using var customized = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatModelProviderFactory>();
                services.AddSingleton<IChatModelProviderFactory>(
                    new StaticChatModelProviderFactory(provider));
            });
        });

        using var client = customized.CreateClient();
        var homeId = await GetHomeIdAsync(customized.Services, ct);
        var light = await FindDeviceAsync(customized.Services, homeId, "客厅主灯", ct);

        var off = await client.PostAsJsonAsync(
            $"/api/devices/{light.Id}/commands",
            new { capability = "Power", action = "off", parameters = new { } },
            ct);
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);

        var response = await client.PostAsJsonAsync(
            "/api/chat/messages/stream",
            new { homeId, content = "打开客厅主灯" },
            ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(ct);
        var events = ParseEvents(body);

        var done = Assert.Single(events, item => item.GetProperty("type").GetString() == "done");
        Assert.Contains("已打开客厅主灯", done.GetProperty("content").GetString());

        var toolResult = Assert.Single(events, item => item.GetProperty("type").GetString() == "tool_result");
        Assert.True(toolResult.GetProperty("ok").GetBoolean());

        var updated = await FindDeviceAsync(customized.Services, homeId, "客厅主灯", ct);
        Assert.Equal("on", Text(updated, Capability.Power));

        var conversationId = done.GetProperty("conversationId").GetGuid();
        using var scope = customized.Services.CreateScope();
        var invocations = scope.ServiceProvider.GetRequiredService<HomeAI.Ai.Decision.IToolInvocationStore>();
        var records = await invocations.ListAsync(conversationId, 10, ct);

        Assert.Contains(records, record => record.ToolName == "ControlDevice" && record.Status == "Succeeded");
    }

    private static async Task<Guid> GetHomeIdAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }

    private static async Task<DeviceSummary> FindDeviceAsync(
        IServiceProvider services,
        Guid homeId,
        string name,
        CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IDeviceQueryService>();
        var device = await query.FindAsync(homeId, name, cancellationToken);

        Assert.NotNull(device);
        return device!;
    }

    private static string? Text(DeviceSummary device, Capability capability)
    {
        if (!device.Values.TryGetValue(capability, out var value) || value is null)
        {
            return null;
        }

        return value is JsonElement element
            ? element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString()
            : Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static List<JsonElement> ParseEvents(string body)
    {
        var events = new List<JsonElement>();
        var document = new JsonDocumentOptions { AllowTrailingCommas = true };

        foreach (var line in body.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var payload = trimmed[5..].Trim();
            if (payload.Length == 0)
            {
                continue;
            }

            using var json = JsonDocument.Parse(payload, document);
            events.Add(json.RootElement.Clone());
        }

        return events;
    }
}
