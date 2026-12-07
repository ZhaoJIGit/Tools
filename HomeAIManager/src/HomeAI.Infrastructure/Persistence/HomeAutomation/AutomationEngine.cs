using System.Collections.Concurrent;
using System.Text.Json;
using HomeAI.Automation.Rules;
using HomeAI.Automation.Scenes;
using HomeAI.Automation.Scheduling;
using HomeAI.Devices.Abstractions;
using HomeAI.Devices.Models;
using HomeAI.Domain.Entities;
using HomeAI.Domain.Enums;
using HomeAI.Infrastructure.Persistence;
using HomeAI.Shared.Events;
using HomeAI.Shared.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AutomationEntity = HomeAI.Domain.Entities.Automation;

namespace HomeAI.Infrastructure.Persistence.HomeAutomation;

/// <summary>
/// 确定性自动化引擎：设备事件/定时触发 → 条件 → 冲突/冷却 → 动作 → 执行记录。
/// 不依赖大模型。延时动作写入 ScheduledJobs，由调度器续跑。
/// </summary>
public sealed class AutomationEngine : BackgroundService, IAutomationEngine, IScheduledJobHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDeviceStateStore _stateStore;
    private readonly SceneEventHub _sceneEvents;
    private readonly ConflictArbiter _conflicts;
    private readonly IScheduler _scheduler;
    private readonly IClock _clock;
    private readonly ILogger<AutomationEngine> _logger;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _reloadGate = new(1, 1);
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastRun = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastFiredMinute = new();
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _pendingFor = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _recentFingerprints = new();

    private volatile bool _reloadRequested = true;
    private List<AutomationRuleDefinition> _rules = [];

    public AutomationEngine(
        IServiceScopeFactory scopeFactory,
        IDeviceStateStore stateStore,
        SceneEventHub sceneEvents,
        ConflictArbiter conflicts,
        IScheduler scheduler,
        IClock clock,
        ILogger<AutomationEngine> logger)
    {
        _scopeFactory = scopeFactory;
        _stateStore = stateStore;
        _sceneEvents = sceneEvents;
        _conflicts = conflicts;
        _scheduler = scheduler;
        _clock = clock;
        _logger = logger;
    }

    public JobSourceType SourceType => JobSourceType.Automation;

    public async Task ReloadAsync(CancellationToken cancellationToken = default)
    {
        _reloadRequested = true;
        await ReloadRulesAsync(cancellationToken);
    }

    private async Task ReloadRulesAsync(CancellationToken cancellationToken)
    {
        await _reloadGate.WaitAsync(cancellationToken);

        try
        {
            await LoadRulesAsync(cancellationToken);
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _stateStore.Changed += OnStateChanged;
        _sceneEvents.SceneExecuted += OnSceneExecuted;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (_reloadRequested)
                {
                    await ReloadRulesAsync(stoppingToken);
                }

                await timer.WaitForNextTickAsync(stoppingToken);
                await EvaluateTimeTriggersAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            _stateStore.Changed -= OnStateChanged;
            _sceneEvents.SceneExecuted -= OnSceneExecuted;
        }
    }

    private void OnStateChanged(object? sender, DeviceStateChanged change)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await EvaluateDeviceChangeAsync(change, CancellationToken.None);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "自动化设备事件处理失败 {DeviceId}", change.DeviceId);
            }
        });
    }

    private void OnSceneExecuted(Guid sceneId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await _gate.WaitAsync();
                try
                {
                    foreach (var rule in _rules.Where(rule =>
                                 rule.Trigger.Type == "scene" && rule.Trigger.SceneId == sceneId))
                    {
                        await TryExecuteAsync(rule, _clock.UtcNow, change: null, CancellationToken.None);
                    }
                }
                finally
                {
                    _gate.Release();
                }
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "场景触发规则失败 {SceneId}", sceneId);
            }
        });
    }

    private async Task LoadRulesAsync(CancellationToken cancellationToken)
    {
        _reloadRequested = false;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        var entities = await db.Automations
            .AsNoTracking()
            .Where(rule => rule.Enabled && !rule.IsDeleted)
            .ToListAsync(cancellationToken);

        _rules = entities
            .Select(Map)
            .Where(rule => rule is not null)
            .Select(rule => rule!)
            .ToList();
    }

    private async Task EvaluateDeviceChangeAsync(DeviceStateChanged change, CancellationToken cancellationToken)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            var now = _clock.UtcNow;

            foreach (var rule in _rules)
            {
                if (rule.Trigger.Type is "time")
                {
                    continue;
                }

                if (!TriggerMatcher.Matches(rule.Trigger, change, _stateStore, now))
                {
                    if (_pendingFor.TryRemove(rule.Id, out var pending))
                    {
                        pending.Cancel();
                        pending.Dispose();
                    }

                    continue;
                }

                if (rule.Trigger.ForSeconds > 0)
                {
                    ScheduleDurationCheck(rule);
                    continue;
                }

                var fingerprint = $"{rule.Id:N}|{change.DeviceId:N}|{rule.Trigger.Capability}|{rule.Trigger.To}";

                if (_recentFingerprints.TryGetValue(fingerprint, out var lastSeen)
                    && lastSeen.AddSeconds(2) > now)
                {
                    continue;
                }

                _recentFingerprints[fingerprint] = now;
                await TryExecuteAsync(rule, now, change, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void ScheduleDurationCheck(AutomationRuleDefinition rule)
    {
        if (_pendingFor.ContainsKey(rule.Id))
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _pendingFor[rule.Id] = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(rule.Trigger.ForSeconds), cts.Token);

                if (TriggerMatcher.Holds(rule.Trigger, _stateStore, _clock.UtcNow))
                {
                    await _gate.WaitAsync(cts.Token);
                    try
                    {
                        await TryExecuteAsync(rule, _clock.UtcNow, change: null, cts.Token);
                    }
                    finally
                    {
                        _gate.Release();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                _pendingFor.TryRemove(rule.Id, out _);
                cts.Dispose();
            }
        }, CancellationToken.None);
    }

    private async Task EvaluateTimeTriggersAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        foreach (var rule in _rules.Where(rule => rule.Trigger.Type == "time"))
        {
            if (!TriggerMatcher.Matches(rule.Trigger, null, _stateStore, now))
            {
                continue;
            }

            var minute = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero);

            if (_lastFiredMinute.TryGetValue(rule.Id, out var last) && last == minute)
            {
                continue;
            }

            _lastFiredMinute[rule.Id] = minute;
            await TryExecuteAsync(rule, now, change: null, cancellationToken);
        }
    }

    private async Task TryExecuteAsync(
        AutomationRuleDefinition rule,
        DateTimeOffset now,
        DeviceStateChanged? change,
        CancellationToken cancellationToken)
    {
        var triggerSnapshot = TriggerSnapshotFactory.Create(rule.Trigger, change, now);

        if (rule.MaxRunsPerHour is int maxRunsPerHour)
        {
            using var rateScope = _scopeFactory.CreateScope();
            var rateDb = rateScope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
            var recentRuns = await rateDb.AutomationRuns
                .AsNoTracking()
                .Where(run => run.AutomationId == rule.Id)
                .ToListAsync(cancellationToken);

            if (recentRuns.Count(run => run.TriggeredAt >= now.AddHours(-1)) >= maxRunsPerHour)
            {
                await SaveSkippedAsync(rule, "rate_limited", triggerSnapshot, null, cancellationToken);
                return;
            }
        }

        if (_lastRun.TryGetValue(rule.Id, out var last)
            && rule.CooldownSeconds > 0
            && last.AddSeconds(rule.CooldownSeconds) > now)
        {
            await SaveSkippedAsync(rule, "cooldown", triggerSnapshot, null, cancellationToken);
            return;
        }

        using var scope = _scopeFactory.CreateScope();
        var evaluator = scope.ServiceProvider.GetRequiredService<IConditionEvaluator>();

        var matched = evaluator.Evaluate(rule.Conditions, rule.HomeId, now, out var trace);
        var conditionResult = AutomationJson.Serialize(trace);

        if (!matched)
        {
            await SaveSkippedAsync(rule, "condition_false", triggerSnapshot, conditionResult, cancellationToken);
            return;
        }

        var deviceIds = rule.Actions
            .Where(action => action.Type == "device" && action.DeviceId is not null)
            .Select(action => action.DeviceId!.Value);

        var decision = await _conflicts.AcquireAsync(
            deviceIds,
            rule.Priority,
            rule.ConflictPolicy,
            rule.Id,
            cancellationToken);

        if (!decision.Acquired)
        {
            await SaveSkippedAsync(
                rule,
                decision.SkipReason ?? "conflict",
                triggerSnapshot,
                conditionResult,
                cancellationToken);
            return;
        }

        _lastRun[rule.Id] = now;
        var runId = await CreateRunAsync(rule, triggerSnapshot, conditionResult, now, cancellationToken);
        await ExecuteActionsAsync(rule, 0, runId, [], cancellationToken);
    }

    private async Task ExecuteActionsAsync(
        AutomationRuleDefinition rule,
        int startIndex,
        Guid runId,
        IReadOnlyList<JsonElement> priorResults,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var hub = scope.ServiceProvider.GetRequiredService<IDeviceControlHub>();
        var scenes = scope.ServiceProvider.GetRequiredService<ISceneService>();
        var notifier = scope.ServiceProvider.GetRequiredService<IRealtimeNotifier>();

        var results = new List<JsonElement>(priorResults);
        var failed = false;
        var stopped = false;

        for (var index = startIndex; index < rule.Actions.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var action = rule.Actions[index];

            if (stopped)
            {
                results.Add(ToElement(new { type = action.Type, index, status = "NotRun" }));
                continue;
            }

            try
            {
                switch (action.Type)
                {
                    case "device" when action.DeviceId is { } deviceId
                        && Enum.TryParse<Capability>(action.Capability, ignoreCase: true, out var capability):
                    {
                        var result = await hub.ExecuteAsync(
                            new DeviceCommand(deviceId, capability, action.Action ?? "set", action.Parameters),
                            new CommandContext(ActorType.Automation, ActorId: rule.Id.ToString(), UserConfirmed: true),
                            cancellationToken);

                        results.Add(ToElement(new
                        {
                            type = "device",
                            index,
                            deviceId,
                            status = result.Status.ToString(),
                            result.ErrorCode
                        }));

                        failed |= !result.IsSuccess;
                        stopped = !result.IsSuccess && !rule.ContinueOnError;
                        break;
                    }

                    case "scene" when action.SceneId is { } sceneId:
                    {
                        var result = await scenes.ExecuteAsync(
                            rule.HomeId,
                            sceneId.ToString(),
                            new CommandContext(ActorType.Automation, ActorId: rule.Id.ToString(), UserConfirmed: true),
                            cancellationToken);

                        results.Add(ToElement(new
                        {
                            type = "scene",
                            index,
                            sceneId,
                            status = result.Status,
                            result.ErrorCode
                        }));

                        failed |= result.Status != "Succeeded";
                        stopped = result.Status != "Succeeded" && !rule.ContinueOnError;
                        break;
                    }

                    case "delay" when index + 1 < rule.Actions.Count:
                    {
                        var seconds = Math.Clamp(action.Seconds, 0, 3600);
                        var payload = new AutomationDelayPayload
                        {
                            AutomationId = rule.Id,
                            RunId = runId,
                            NextActionIndex = index + 1,
                            PriorResultsJson = AutomationJson.Serialize(results)
                        };

                        var jobId = await _scheduler.ScheduleAsync(
                            new ScheduledAction(
                                rule.HomeId,
                                JobSourceType.Automation,
                                rule.Id,
                                AutomationJson.Serialize(payload)),
                            _clock.UtcNow.AddSeconds(seconds),
                            cancellationToken);

                        results.Add(ToElement(new
                        {
                            type = "delay",
                            index,
                            seconds,
                            status = "Scheduled",
                            jobId
                        }));

                        return;
                    }

                    case "delay":
                        results.Add(ToElement(new
                        {
                            type = "delay",
                            index,
                            seconds = Math.Clamp(action.Seconds, 0, 3600),
                            status = "Skipped"
                        }));
                        break;

                    case "notify":
                        await notifier.PublishAsync(
                            "automation.notify",
                            new { message = action.Message ?? rule.Name },
                            cancellationToken);
                        results.Add(ToElement(new { type = "notify", index, action.Message }));
                        break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                failed = true;
                results.Add(ToElement(new { type = action.Type, index, error = exception.Message }));
                stopped = !rule.ContinueOnError;
            }
        }

        await CompleteRunAsync(
            runId,
            failed ? AutomationRunStatus.PartiallyFailed : AutomationRunStatus.Succeeded,
            AutomationJson.Serialize(results),
            null,
            cancellationToken);
    }

    public async Task HandleAsync(ScheduledJobDescriptor job, CancellationToken cancellationToken = default)
    {
        var payload = AutomationJson.Deserialize<AutomationDelayPayload>(job.PayloadJson);

        if (payload is null)
        {
            throw new InvalidOperationException("延时任务载荷无效");
        }

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        var entity = await db.Automations
            .AsNoTracking()
            .FirstOrDefaultAsync(rule => rule.Id == payload.AutomationId && !rule.IsDeleted, cancellationToken);

        if (entity is null)
        {
            await CompleteRunAsync(
                payload.RunId,
                AutomationRunStatus.Failed,
                null,
                "automation_missing",
                cancellationToken);
            return;
        }

        var rule = Map(entity);

        if (rule is null)
        {
            throw new InvalidOperationException($"自动化规则无法解析：{payload.AutomationId}");
        }

        var priorResults = AutomationJson.Deserialize<List<JsonElement>>(payload.PriorResultsJson) ?? [];
        await ExecuteActionsAsync(rule, payload.NextActionIndex, payload.RunId, priorResults, cancellationToken);
    }

    private async Task<Guid> CreateRunAsync(
        AutomationRuleDefinition rule,
        string triggerSnapshot,
        string conditionResult,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
        var run = new AutomationRun
        {
            AutomationId = rule.Id,
            TriggeredAt = now,
            Status = AutomationRunStatus.Running,
            TriggerSnapshotJson = triggerSnapshot,
            ConditionResultJson = conditionResult
        };

        db.AutomationRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        return run.Id;
    }

    private async Task CompleteRunAsync(
        Guid runId,
        AutomationRunStatus status,
        string? actionResults,
        string? skipReason,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
            var run = await db.AutomationRuns
                .FirstOrDefaultAsync(item => item.Id == runId, cancellationToken);

            if (run is null)
            {
                return;
            }

            var now = _clock.UtcNow;
            run.Status = status;
            run.FinishedAt = now;
            run.DurationMs = (int)Math.Max(0, (now - run.TriggeredAt).TotalMilliseconds);

            if (actionResults is not null)
            {
                run.ActionResultJson = actionResults;
            }

            if (skipReason is not null)
            {
                run.SkipReason = skipReason;
            }

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "更新自动化执行记录失败 {RunId}", runId);
        }
    }

    private async Task SaveSkippedAsync(
        AutomationRuleDefinition rule,
        string skipReason,
        string triggerSnapshot,
        string? conditionResult,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<HomeAIDbContext>();
            var now = _clock.UtcNow;

            db.AutomationRuns.Add(new AutomationRun
            {
                AutomationId = rule.Id,
                TriggeredAt = now,
                FinishedAt = now,
                Status = AutomationRunStatus.Skipped,
                SkipReason = skipReason,
                TriggerSnapshotJson = triggerSnapshot,
                ConditionResultJson = conditionResult,
                DurationMs = 0
            });

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "写入自动化跳过记录失败 {RuleId}", rule.Id);
        }
    }

    private static JsonElement ToElement(object value)
        => JsonSerializer.SerializeToElement(value, AutomationJson.Options);

    private static AutomationRuleDefinition? Map(AutomationEntity entity)
    {
        var trigger = AutomationJson.Deserialize<TriggerDefinition>(entity.TriggerJson);
        var conditions = AutomationJson.Deserialize<ConditionNode>(entity.ConditionsJson);
        var actions = AutomationJson.Deserialize<List<ActionDefinition>>(entity.ActionsJson);

        if (trigger is null || actions is null)
        {
            return null;
        }

        return new AutomationRuleDefinition
        {
            Id = entity.Id,
            HomeId = entity.HomeId,
            Name = entity.Name,
            Enabled = entity.Enabled,
            Priority = entity.Priority,
            ConflictPolicy = entity.ConflictPolicy,
            Trigger = trigger,
            Conditions = conditions,
            Actions = actions,
            ContinueOnError = entity.ContinueOnError,
            CooldownSeconds = entity.CooldownSeconds,
            MaxRunsPerHour = entity.MaxRunsPerHour
        };
    }
}
