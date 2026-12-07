using HomeAI.Devices.Models;
using HomeAI.Shared.Time;

namespace HomeAI.Devices.Control;

/// <summary>
/// 短 TTL 幂等缓存，防止重复命令在短时间内重复落到设备。
/// </summary>
public sealed class CommandIdempotencyCache
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(5);
    private const int MaxEntries = 5000;

    private readonly IClock _clock;
    private readonly Dictionary<string, (DateTimeOffset ExpiresAt, CommandResult Result)> _entries = new();

    public CommandIdempotencyCache(IClock clock)
    {
        _clock = clock;
    }

    public bool TryGet(string key, out CommandResult result)
    {
        lock (_entries)
        {
            if (!_entries.TryGetValue(key, out var entry))
            {
                result = null!;
                return false;
            }

            if (entry.ExpiresAt <= _clock.UtcNow)
            {
                _entries.Remove(key);
                result = null!;
                return false;
            }

            result = entry.Result with { IdempotentHit = true };
            return true;
        }
    }

    public void Set(string key, CommandResult result)
    {
        lock (_entries)
        {
            if (_entries.Count >= MaxEntries)
            {
                var now = _clock.UtcNow;
                foreach (var expired in _entries.Where(item => item.Value.ExpiresAt <= now).Select(item => item.Key).ToList())
                {
                    _entries.Remove(expired);
                }

                if (_entries.Count >= MaxEntries)
                {
                    _entries.Clear();
                }
            }

            _entries[key] = (_clock.UtcNow.Add(Ttl), result);
        }
    }
}
