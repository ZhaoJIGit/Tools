using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Scenarios;

/// <summary>自动化/安防/厨房场景端到端脚本。</summary>
[Collection(ScenarioCollection.Name)]
public sealed class AutomationScenarioTests : IDisposable
{
    private readonly TestWebAppFactory _factory = new();
    private readonly HttpClient _client;

    public AutomationScenarioTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Device_state_rule_turns_on_target_and_records_snapshot()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);
        var source = await DeviceAsync(homeId, "客厅主灯", ct);
        var target = await DeviceAsync(homeId, "主卧主灯", ct);

        await CommandAsync(target.Id, "Power", "off", ct);
        await CommandAsync(source.Id, "Power", "off", ct);

        var ruleId = await CreateRuleAsync(
            homeId,
            $"E2E 灯联动-{Guid.NewGuid():N}",
            new { type = "device_state", deviceId = source.Id, capability = "Power", to = "on" },
            new
            {
                type = "device",
                deviceId = target.Id,
                capability = "Power",
                action = "on",
                parameters = new { }
            },
            ct);

        try
        {
            await CommandAsync(source.Id, "Power", "on", ct);
            await WaitUntilAsync(
                async () => (await RunsAsync(ruleId, ct)).Any(run => run.Status == AutomationRunStatus.Succeeded),
                ct);

            var run = (await RunsAsync(ruleId, ct)).First();
            Assert.False(string.IsNullOrWhiteSpace(run.TriggerSnapshotJson));
            Assert.False(string.IsNullOrWhiteSpace(run.ConditionResultJson));
            Assert.False(string.IsNullOrWhiteSpace(run.ActionResultJson));

            var updated = await DeviceAsync(homeId, "主卧主灯", ct);
            Assert.Equal("on", Text(updated, Capability.Power));
        }
        finally
        {
            await _client.DeleteAsync($"/api/automations/{ruleId}", ct);
        }
    }

    [Fact]
    public async Task Security_rule_reacts_to_unlock()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);
        var lockDevice = await DeviceAsync(homeId, "入户门锁", ct);
        var light = await DeviceAsync(homeId, "客厅主灯", ct);

        await CommandAsync(light.Id, "Power", "off", ct);
        await HubCommandAsync(lockDevice.Id, Capability.LockState, "lock", ct);

        var ruleId = await CreateRuleAsync(
            homeId,
            $"E2E 安防联动-{Guid.NewGuid():N}",
            new { type = "device_state", deviceId = lockDevice.Id, capability = "LockState", to = "unlocked" },
            new
            {
                type = "device",
                deviceId = light.Id,
                capability = "Power",
                action = "on",
                parameters = new { }
            },
            ct);

        try
        {
            await HubCommandAsync(lockDevice.Id, Capability.LockState, "unlock", ct);
            await WaitUntilAsync(
                async () => (await RunsAsync(ruleId, ct)).Any(run => run.Status == AutomationRunStatus.Succeeded),
                ct);

            Assert.Equal("on", Text(await DeviceAsync(homeId, "客厅主灯", ct), Capability.Power));
        }
        finally
        {
            await HubCommandAsync(lockDevice.Id, Capability.LockState, "lock", ct);
            await CommandAsync(light.Id, "Power", "off", ct);
            await _client.DeleteAsync($"/api/automations/{ruleId}", ct);
        }
    }

    [Fact]
    public async Task Kitchen_hood_and_stove_follow_manual_user_controls()
    {
        var ct = TestContext.Current.CancellationToken;
        var homeId = await GetHomeIdAsync(ct);
        var hood = await DeviceAsync(homeId, "厨房油烟机", ct);
        var stove = await DeviceAsync(homeId, "厨房燃气灶", ct);

        var hoodOn = await CommandAsync(hood.Id, "Power", "on", ct);
        Assert.Equal("Succeeded", hoodOn.GetProperty("status").GetString());
        Assert.Equal("on", Text(await DeviceAsync(homeId, "厨房油烟机", ct), Capability.Power));

        var stoveOn = await CommandAsync(stove.Id, "Power", "on", ct);
        Assert.Equal("Succeeded", stoveOn.GetProperty("status").GetString());
        Assert.Equal("on", Text(await DeviceAsync(homeId, "厨房燃气灶", ct), Capability.Power));

        await HubCommandAsync(stove.Id, Capability.Power, "off", ct);
        await CommandAsync(hood.Id, "Power", "off", ct);
    }

    private async Task<Guid> CreateRuleAsync(
        Guid homeId,
        string name,
        object trigger,
        object action,
        CancellationToken cancellationToken)
    {
        var response = await _client.PostAsJsonAsync("/api/automations", new
        {
            homeId,
            name,
            enabled = true,
            priority = 80,
            conflictPolicy = "Skip",
            trigger,
            conditions = (object?)null,
            actions = new[] { action },
            continueOnError = false,
            cooldownSeconds = 0,
            maxRunsPerHour = (int?)null
        }, cancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return created.GetProperty("id").GetGuid();
    }

    private async Task<List<HomeAI.Domain.Entities.AutomationRun>> RunsAsync(
        Guid ruleId,
        CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.AutomationRuns
            .AsNoTracking()
            .Where(run => run.AutomationId == ruleId)
            .ToListAsync(cancellationToken);
    }

    private async Task<JsonElement> CommandAsync(
        Guid deviceId,
        string capability,
        string action,
        CancellationToken cancellationToken)
    {
        var response = await _client.PostAsJsonAsync(
            $"/api/devices/{deviceId}/commands",
            new { capability, action, parameters = new { } },
            cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }

    private async Task HubCommandAsync(
        Guid deviceId,
        Capability capability,
        string action,
        CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var hub = scope.ServiceProvider.GetRequiredService<IDeviceControlHub>();
        var result = await hub.ExecuteAsync(
            new DeviceCommand(deviceId, capability, action, new Dictionary<string, object?>()),
            new CommandContext(ActorType.User, UserConfirmed: true),
            cancellationToken);

        Assert.True(result.IsSuccess, result.ErrorMessage);
    }

    private async Task<DeviceSummary> DeviceAsync(
        Guid homeId,
        string name,
        CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IDeviceQueryService>();
        var device = await query.FindAsync(homeId, name, cancellationToken);

        Assert.NotNull(device);
        return device!;
    }

    private async Task<Guid> GetHomeIdAsync(CancellationToken cancellationToken)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        return await db.Homes.Select(home => home.Id).FirstAsync(cancellationToken);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(8);

        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(150, cancellationToken);
        }

        Assert.Fail("等待条件超时");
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
}
