using HomeAI.Automation.Scheduling;
using HomeAI.Shared.Time;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HomeAI.Infrastructure.Scheduling;

/// <summary>
/// 每秒领取到期的 ScheduledJobs 并分发给对应处理器。
/// 启动时执行重启恢复：Claimed → Pending，超时未执行 → Failed(missed)。
/// </summary>
public sealed class ScheduledJobProcessor : BackgroundService
{
    private static readonly TimeSpan MissedGrace = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IClock _clock;
    private readonly ILogger<ScheduledJobProcessor> _logger;

    public ScheduledJobProcessor(
        IServiceScopeFactory scopeFactory,
        IClock clock,
        ILogger<ScheduledJobProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(stoppingToken);

        using var timer = new PeriodicTimer(PollInterval);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await ProcessDueAsync(stoppingToken);
                await timer.WaitForNextTickAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RecoverAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IScheduledJobStore>();
            var recovered = await store.RecoverInterruptedAsync(_clock.UtcNow, MissedGrace, cancellationToken);

            if (recovered > 0)
            {
                _logger.LogInformation("调度任务重启恢复完成，处理 {Count} 条", recovered);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "调度任务重启恢复失败");
        }
    }

    private async Task ProcessDueAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IScheduledJobStore>();
            var jobs = await store.ClaimDueAsync(_clock.UtcNow, 20, cancellationToken);
            var handlers = scope.ServiceProvider
                .GetServices<IScheduledJobHandler>()
                .ToDictionary(handler => handler.SourceType);

            foreach (var job in jobs)
            {
                if (!handlers.TryGetValue(job.SourceType, out var handler))
                {
                    await store.MarkFailedAsync(
                        job.Id,
                        $"no_handler:{job.SourceType}",
                        _clock.UtcNow,
                        cancellationToken);
                    continue;
                }

                try
                {
                    await handler.HandleAsync(job, cancellationToken);
                    await store.MarkDoneAsync(job.Id, _clock.UtcNow, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "调度任务执行失败 {JobId} {SourceType}", job.Id, job.SourceType);
                    await store.MarkFailedAsync(
                        job.Id,
                        exception.Message,
                        _clock.UtcNow,
                        cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "调度任务轮询失败，下一周期重试");
        }
    }
}
