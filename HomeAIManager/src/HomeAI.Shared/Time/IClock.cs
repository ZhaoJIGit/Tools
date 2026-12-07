namespace HomeAI.Shared.Time;

/// <summary>
/// 全局时钟。业务代码禁止直接使用 DateTimeOffset.UtcNow，便于自动化测试。
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    private readonly TimeProvider _timeProvider;

    public SystemClock(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public DateTimeOffset UtcNow => _timeProvider.GetUtcNow();
}
