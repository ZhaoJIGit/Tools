using HomeAI.Automation.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace HomeAI.Infrastructure.Scheduling;

public sealed class ScheduledJobScheduler : IScheduler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ScheduledJobScheduler(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<Guid> ScheduleAsync(
        ScheduledAction action,
        DateTimeOffset runAt,
        CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IScheduledJobStore>();
        return await store.EnqueueAsync(action, runAt, cancellationToken);
    }

    public async Task CancelAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IScheduledJobStore>();
        await store.CancelAsync(jobId, cancellationToken);
    }
}
