using System.Text.Json;
using HomeAI.Ai.Abstractions;
using HomeAI.Ai.Models;
using HomeAI.Domain.Enums;
using HomeAI.Shared.Results;
using HomeAI.Shared.Time;

namespace HomeAI.Ai.Agent;

public enum ConfirmationStatus
{
    Pending,
    Confirmed,
    Rejected,
    Expired,
    Failed
}

public sealed record ConfirmationSnapshot(
    Guid Token,
    Guid HomeId,
    Guid? ConversationId,
    string ToolName,
    string ArgumentsJson,
    string Summary,
    string? Reason,
    string? ActorId,
    string? CorrelationId,
    bool IsNight,
    bool IsAway,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    ConfirmationStatus Status,
    bool? Ok,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record ConfirmationExecution(
    ConfirmationStatus Status,
    bool? Ok,
    ToolCallResult? Result,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>
/// 危险操作确认：令牌 60s 有效、一次性；重复确认返回已有结果，不重复执行。
/// 待确认项保存在内存中，不跨进程/重启。
/// </summary>
public sealed class ConfirmationService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan Retention = TimeSpan.FromMinutes(10);

    private readonly object _gate = new();
    private readonly Dictionary<Guid, Entry> _entries = new();
    private readonly IClock _clock;

    public ConfirmationService(IClock clock)
    {
        _clock = clock;
    }

    public ConfirmationSnapshot Create(
        ToolContext context,
        string toolName,
        string argumentsJson,
        string? reason)
    {
        var now = _clock.UtcNow;
        var token = Guid.NewGuid();
        var snapshot = new ConfirmationSnapshot(
            token,
            context.HomeId,
            context.ConversationId,
            toolName,
            argumentsJson,
            BuildSummary(toolName, argumentsJson, reason),
            reason,
            context.ActorId,
            context.CorrelationId,
            context.IsNight,
            context.IsAway,
            now,
            now + Lifetime,
            ConfirmationStatus.Pending,
            null,
            null,
            null);

        lock (_gate)
        {
            Prune(now);
            _entries[token] = new Entry(snapshot);
        }

        return snapshot;
    }

    public ConfirmationSnapshot? Get(Guid token)
    {
        var now = _clock.UtcNow;

        lock (_gate)
        {
            if (!_entries.TryGetValue(token, out var entry))
            {
                return null;
            }

            ExpireIfNeeded(entry, now);
            return entry.Snapshot;
        }
    }

    public ConfirmationSnapshot? Reject(Guid token)
    {
        var now = _clock.UtcNow;

        lock (_gate)
        {
            if (!_entries.TryGetValue(token, out var entry))
            {
                return null;
            }

            ExpireIfNeeded(entry, now);

            if (entry.Snapshot.Status == ConfirmationStatus.Pending)
            {
                entry.Snapshot = entry.Snapshot with { Status = ConfirmationStatus.Rejected };
            }

            return entry.Snapshot;
        }
    }

    public async Task<ConfirmationExecution?> ConfirmAsync(
        Guid token,
        IToolRegistry registry,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        ConfirmationSnapshot snapshot;

        lock (_gate)
        {
            if (!_entries.TryGetValue(token, out var entry))
            {
                return null;
            }

            ExpireIfNeeded(entry, now);

            if (entry.Snapshot.Status != ConfirmationStatus.Pending)
            {
                return ToExecution(entry);
            }

            // 先在锁内消费令牌，保证并发/重复确认不会二次执行。
            entry.Snapshot = entry.Snapshot with { Status = ConfirmationStatus.Confirmed };
            snapshot = entry.Snapshot;
        }

        try
        {
            JsonElement arguments;

            using (var document = JsonDocument.Parse(
                       string.IsNullOrWhiteSpace(snapshot.ArgumentsJson) ? "{}" : snapshot.ArgumentsJson))
            {
                arguments = document.RootElement.Clone();
            }

            // 用户确认后以用户身份重新提交，安全策略仍会再次校验。
            var context = new ToolContext(
                snapshot.HomeId,
                snapshot.ConversationId,
                ActorType.User,
                snapshot.ActorId,
                snapshot.CorrelationId,
                UserConfirmed: true,
                IsNight: snapshot.IsNight,
                IsAway: snapshot.IsAway);

            var result = await registry.InvokeAsync(
                snapshot.ToolName,
                arguments,
                context,
                cancellationToken);

            lock (_gate)
            {
                if (_entries.TryGetValue(token, out var entry))
                {
                    entry.Result = result;
                    entry.Snapshot = entry.Snapshot with
                    {
                        Ok = result.Ok,
                        ErrorCode = result.Error?.Code,
                        ErrorMessage = result.Error?.Message
                    };
                }
            }

            return new ConfirmationExecution(ConfirmationStatus.Confirmed, result.Ok, result, result.Error?.Code, result.Error?.Message);
        }
        catch (Exception exception)
        {
            lock (_gate)
            {
                if (_entries.TryGetValue(token, out var entry))
                {
                    entry.Snapshot = entry.Snapshot with
                    {
                        Status = ConfirmationStatus.Failed,
                        Ok = false,
                        ErrorCode = ErrorCodes.InternalError,
                        ErrorMessage = exception.Message
                    };
                }
            }

            return new ConfirmationExecution(
                ConfirmationStatus.Failed,
                false,
                null,
                ErrorCodes.InternalError,
                exception.Message);
        }
    }

    public static string BuildSummary(string toolName, string argumentsJson, string? reason)
    {
        var detail = toolName;

        try
        {
            using var document = JsonDocument.Parse(
                string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            var root = document.RootElement;

            if (string.Equals(toolName, "ControlDevice", StringComparison.OrdinalIgnoreCase))
            {
                var device = ReadString(root, "deviceRef") ?? "未知设备";
                var capability = ReadString(root, "capability") ?? "未知能力";
                var action = ReadString(root, "action") ?? "未知动作";
                var value = root.TryGetProperty("parameters", out var parameters)
                    && parameters.ValueKind == JsonValueKind.Object
                    && parameters.TryGetProperty("value", out var parameterValue)
                        ? $" = {parameterValue}"
                        : string.Empty;

                detail = $"控制设备「{device}」：{capability} {action}{value}";
            }
            else if (string.Equals(toolName, "ControlDevices", StringComparison.OrdinalIgnoreCase)
                && root.TryGetProperty("actions", out var actions)
                && actions.ValueKind == JsonValueKind.Array)
            {
                var devices = actions.EnumerateArray()
                    .Select(action => ReadString(action, "deviceRef") ?? "未知设备")
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                detail = $"多设备执行计划（{actions.GetArrayLength()} 个动作：{string.Join("、", devices)}）";
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                detail = $"{toolName} {argumentsJson}";
            }
        }
        catch (JsonException)
        {
        }

        if (detail.Length > 200)
        {
            detail = detail[..200] + "…";
        }

        return string.IsNullOrWhiteSpace(reason) ? detail : $"{reason}（{detail}）";
    }

    private void ExpireIfNeeded(Entry entry, DateTimeOffset now)
    {
        if (entry.Snapshot.Status == ConfirmationStatus.Pending && entry.Snapshot.ExpiresAt <= now)
        {
            entry.Snapshot = entry.Snapshot with
            {
                Status = ConfirmationStatus.Expired,
                ErrorCode = ErrorCodes.SafetyConfirmationRequired,
                ErrorMessage = "确认令牌已过期"
            };
        }
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var token in _entries
                     .Where(item => item.Value.Snapshot.ExpiresAt + Retention <= now)
                     .Select(item => item.Key)
                     .ToList())
        {
            _entries.Remove(token);
        }
    }

    private static ConfirmationExecution ToExecution(Entry entry)
        => new(
            entry.Snapshot.Status,
            entry.Snapshot.Ok,
            entry.Result,
            entry.Snapshot.ErrorCode,
            entry.Snapshot.ErrorMessage);

    private static string? ReadString(JsonElement element, string propertyName)
        => element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(propertyName, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

    private sealed class Entry
    {
        public Entry(ConfirmationSnapshot snapshot)
        {
            Snapshot = snapshot;
        }

        public ConfirmationSnapshot Snapshot { get; set; }

        public ToolCallResult? Result { get; set; }
    }
}
