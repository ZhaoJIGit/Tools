using HomeAI.Ai.Decision;
using HomeAI.Devices.Abstractions;
using HomeAI.HomeState.Abstractions;
using HomeAI.Domain.Enums;

namespace HomeAI.UnitTests.Ai;

public sealed class SuggestionEngineTests
{
    [Fact]
    public void Gas_alert_produces_critical_suggestion()
    {
        var suggestions = SuggestionEngine.Evaluate(Snapshot(gas: HomeGasState.Alert), []);

        var suggestion = Assert.Single(suggestions);
        Assert.Equal("gas_alert", suggestion.Id);
        Assert.Equal(SuggestionSeverity.Critical, suggestion.Severity);
        Assert.Contains("燃气", suggestion.Reason);
        Assert.False(string.IsNullOrWhiteSpace(suggestion.Action));
    }

    [Fact]
    public void Night_unlocked_door_produces_safety_suggestion()
    {
        var suggestions = SuggestionEngine.Evaluate(
            Snapshot(isNight: true, lockState: HomeLockState.Unlocked),
            []);

        var suggestion = Assert.Single(suggestions);
        Assert.Equal("night_unlock", suggestion.Id);
        Assert.Equal(SuggestionSeverity.Warning, suggestion.Severity);
    }

    [Fact]
    public void Away_with_lights_and_offline_devices_produces_suggestions()
    {
        var devices = new List<DeviceSummary>
        {
            Device("客厅灯", online: true),
            Device("主卧灯", online: false)
        };

        var suggestions = SuggestionEngine.Evaluate(
            Snapshot(occupancy: OccupancyState.Empty, lightsOn: 2, online: 1, total: 2),
            devices);

        Assert.Contains(suggestions, suggestion => suggestion.Id == "away_lights_on");
        Assert.Contains(suggestions, suggestion => suggestion.Id == "devices_offline");
    }

    [Fact]
    public void Open_door_while_away_is_reported()
    {
        var devices = new List<DeviceSummary>
        {
            Device("阳台门", online: true,
                new Dictionary<Capability, object?> { [Capability.DoorState] = "open" })
        };

        var suggestions = SuggestionEngine.Evaluate(
            Snapshot(occupancy: OccupancyState.Empty),
            devices);

        var suggestion = Assert.Single(suggestions);
        Assert.Equal("door_open_away", suggestion.Id);
        Assert.Contains("阳台门", suggestion.Evidence);
    }

    [Fact]
    public void Healthy_home_has_no_suggestions()
    {
        var suggestions = SuggestionEngine.Evaluate(
            Snapshot(occupancy: OccupancyState.Occupied, online: 1, total: 1),
            [Device("客厅灯", online: true)]);

        Assert.Empty(suggestions);
    }

    private static HomeSnapshot Snapshot(
        OccupancyState occupancy = OccupancyState.Occupied,
        bool isNight = false,
        HomeLockState lockState = HomeLockState.Locked,
        HomeGasState gas = HomeGasState.Normal,
        int lightsOn = 0,
        int online = 0,
        int total = 0)
        => new(
            Guid.NewGuid(),
            occupancy,
            isNight,
            lockState,
            gas,
            lightsOn,
            10,
            online,
            total,
            [],
            DateTimeOffset.UtcNow,
            false);

    private static DeviceSummary Device(
        string name,
        bool online,
        IReadOnlyDictionary<Capability, object?>? values = null)
        => new(
            Guid.NewGuid(),
            name,
            DeviceType.Light,
            null,
            online,
            [Capability.Power],
            values ?? new Dictionary<Capability, object?>());
}
