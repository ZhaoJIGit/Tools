using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using HomeAI.Devices.Abstractions;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.IntegrationTests.Scenarios;

/// <summary>典型家庭场景脚本：回家、离家、观影、就寝、起床。</summary>
[Collection(ScenarioCollection.Name)]
public sealed class SceneScenarioTests : IDisposable
{
    private readonly TestWebAppFactory _factory = new();
    private readonly HttpClient _client;

    public SceneScenarioTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Homecoming_turns_on_light_sets_ac_and_curtain()
    {
        var ct = TestContext.Current.CancellationToken;
        await ExecuteSceneAsync("回家模式", ct);

        var light = await DeviceAsync("客厅主灯", ct);
        Assert.Equal("on", Text(light, Capability.Power));
        Assert.Equal(80, Number(light, Capability.Brightness));

        var ac = await DeviceAsync("客厅空调", ct);
        Assert.Equal("cool", Text(ac, Capability.HvacMode));
        Assert.Equal(26, Number(ac, Capability.TargetTemperature));

        var curtain = await DeviceAsync("客厅窗帘", ct);
        Assert.Equal(50, Number(curtain, Capability.Position));
    }

    [Fact]
    public async Task Movie_scene_dims_light_closes_curtain_and_turns_tv_on()
    {
        var ct = TestContext.Current.CancellationToken;
        await ExecuteSceneAsync("观影模式", ct);

        var main = await DeviceAsync("客厅主灯", ct);
        Assert.Equal("off", Text(main, Capability.Power));

        var ambient = await DeviceAsync("客厅氛围灯带", ct);
        Assert.Equal("on", Text(ambient, Capability.Power));
        Assert.Equal(15, Number(ambient, Capability.Brightness));

        Assert.Equal(0, Number(await DeviceAsync("客厅窗帘", ct), Capability.Position));

        var tv = await DeviceAsync("客厅电视", ct);
        Assert.Equal("on", Text(tv, Capability.Power));
        Assert.Equal(20, Number(tv, Capability.Volume));
    }

    [Fact]
    public async Task Leave_home_turns_off_lights_and_closes_covers()
    {
        var ct = TestContext.Current.CancellationToken;
        await ExecuteSceneAsync("全屋灯光", ct);
        await ExecuteSceneAsync("离家模式", ct);

        var homeId = await GetHomeIdAsync(ct);
        using var scope = _factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IDeviceQueryService>();

        var lights = await query.ListAsync(homeId, null, DeviceType.Light, false, 200, ct);
        Assert.NotEmpty(lights);
        Assert.All(lights, light => Assert.Equal("off", Text(light, Capability.Power)));

        var climates = await query.ListAsync(homeId, null, DeviceType.Climate, false, 200, ct);
        Assert.All(climates, climate => Assert.Equal("off", Text(climate, Capability.Power)));

        var covers = await query.ListAsync(homeId, null, DeviceType.Cover, false, 200, ct);
        Assert.All(covers, cover => Assert.Equal(0, Number(cover, Capability.Position)));
    }

    [Fact]
    public async Task Sleep_scene_closes_curtains_turns_off_lights_and_sets_master_ac()
    {
        var ct = TestContext.Current.CancellationToken;
        await ExecuteSceneAsync("睡眠模式", ct);

        var homeId = await GetHomeIdAsync(ct);
        using var scope = _factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IDeviceQueryService>();

        var lights = await query.ListAsync(homeId, null, DeviceType.Light, false, 200, ct);
        Assert.All(lights, light => Assert.Equal("off", Text(light, Capability.Power)));

        var covers = await query.ListAsync(homeId, null, DeviceType.Cover, false, 200, ct);
        Assert.All(covers, cover => Assert.Equal(0, Number(cover, Capability.Position)));

        var ac = await DeviceAsync("主卧空调", ct);
        Assert.Equal(25, Number(ac, Capability.TargetTemperature));
    }

    [Fact]
    public async Task Wake_up_scene_turns_on_master_lights_and_opens_curtain()
    {
        var ct = TestContext.Current.CancellationToken;
        await ExecuteSceneAsync("起床模式", ct);

        var master = await DeviceAsync("主卧主灯", ct);
        Assert.Equal("on", Text(master, Capability.Power));
        Assert.Equal(60, Number(master, Capability.Brightness));

        Assert.Equal(80, Number(await DeviceAsync("主卧窗帘", ct), Capability.Position));
        Assert.Equal("on", Text(await DeviceAsync("主卫镜前灯", ct), Capability.Power));
    }

    private async Task ExecuteSceneAsync(string name, CancellationToken cancellationToken)
    {
        var homeId = await GetHomeIdAsync(cancellationToken);
        var scenes = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/scenes?homeId={homeId}",
            cancellationToken);

        var scene = scenes.GetProperty("scenes").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == name);
        var sceneId = scene.GetProperty("id").GetGuid();

        var response = await _client.PostAsync(
            $"/api/scenes/{sceneId}/execute?homeId={homeId}",
            null,
            cancellationToken);

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        Assert.True(
            result.GetProperty("status").GetString() == "Succeeded",
            result.GetRawText());
    }

    private async Task<DeviceSummary> DeviceAsync(string name, CancellationToken cancellationToken)
    {
        var homeId = await GetHomeIdAsync(cancellationToken);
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

    private static string? Text(DeviceSummary device, Capability capability)
    {
        if (!device.Values.TryGetValue(capability, out var value) || value is null)
        {
            return null;
        }

        if (value is JsonElement element)
        {
            return element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : element.ToString();
        }

        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static double? Number(DeviceSummary device, Capability capability)
    {
        var text = Text(device, capability);

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
