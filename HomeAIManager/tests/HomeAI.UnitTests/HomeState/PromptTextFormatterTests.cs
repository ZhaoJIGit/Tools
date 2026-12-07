using HomeAI.HomeState.Abstractions;
using HomeAI.HomeState.Prompting;

namespace HomeAI.UnitTests.HomeState;

public sealed class PromptTextFormatterTests
{
    [Fact]
    public void Home_snapshot_marks_unknown_values_explicitly()
    {
        var snapshot = new HomeSnapshot(
            Guid.NewGuid(),
            OccupancyState.Unknown,
            true,
            HomeLockState.Unknown,
            HomeGasState.Unknown,
            0,
            0,
            0,
            0,
            [],
            DateTimeOffset.UtcNow,
            false);

        var text = PromptTextFormatter.FormatHome(snapshot);

        Assert.Contains("在家状态：未知", text);
        Assert.Contains("昼夜：夜间", text);
        Assert.Contains("门锁：未知", text);
        Assert.Contains("燃气：未知", text);
    }

    [Fact]
    public void Preference_line_contains_label_value_and_source()
    {
        var lines = PromptTextFormatter.FormatPreferences(
            [new UserPreference("temperature", "24", "Explicit")]);

        var line = Assert.Single(lines);
        Assert.Contains("温度偏好：24", line);
        Assert.Contains("显式配置", line);
    }

    [Fact]
    public void Memory_line_contains_confidence_tags_and_source()
    {
        var now = DateTimeOffset.UtcNow;
        var lines = PromptTextFormatter.FormatMemories(
        [
            new MemoryRecord(Guid.NewGuid(), null, "用户喜欢暖色灯光", ["灯光"], 0.8, null, now, now)
        ]);

        var line = Assert.Single(lines);
        Assert.Contains("用户喜欢暖色灯光", line);
        Assert.Contains("置信度 80%", line);
        Assert.Contains("标签：灯光", line);
        Assert.Contains("来源：手动录入", line);
    }

    [Fact]
    public void Empty_preferences_produce_no_lines()
    {
        Assert.Empty(PromptTextFormatter.FormatPreferences([]));
    }

    [Fact]
    public void Formats_json_scalars_for_prompt()
    {
        Assert.Equal("26", PromptTextFormatter.FormatValue("26"));
        Assert.Equal("暖色", PromptTextFormatter.FormatValue("\"暖色\""));
        Assert.Equal("是", PromptTextFormatter.FormatValue("true"));
    }
}
