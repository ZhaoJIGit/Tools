namespace HomeAI.Shared.Events;

/// <summary>
/// 进程内领域事件标记。具体事件类型由所属模块定义。
/// </summary>
public interface IHomeEvent
{
    DateTimeOffset OccurredAt { get; }

    string? CorrelationId { get; }
}

public interface IEventBus
{
    ValueTask PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        where TEvent : IHomeEvent;

    /// <summary>
    /// 订阅事件；释放返回值即取消订阅。处理器异常不得影响其他订阅者。
    /// </summary>
    IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
        where TEvent : IHomeEvent;
}

/// <summary>
/// 实时推送端口，具体实现（WebSocket）位于 Api 层。
/// </summary>
public interface IRealtimeNotifier
{
    ValueTask PublishAsync(string topic, object payload, CancellationToken cancellationToken = default);
}
