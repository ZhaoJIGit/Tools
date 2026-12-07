using System.Collections.Concurrent;

namespace HomeAI.HomeState.Abstractions;

/// <summary>轻量 TTL 缓存；时间为外部传入，便于固定时钟测试。</summary>
public sealed class TtlCache<TKey, TValue> where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, Entry> _entries = new();

    public bool TryGet(TKey key, DateTimeOffset now, out TValue value)
    {
        if (_entries.TryGetValue(key, out var entry) && entry.ExpiresAt > now)
        {
            value = entry.Value;
            return true;
        }

        _entries.TryRemove(key, out _);
        value = default!;
        return false;
    }

    public void Set(TKey key, TValue value, DateTimeOffset now, TimeSpan ttl)
        => _entries[key] = new Entry(value, now + ttl);

    public void Remove(TKey key) => _entries.TryRemove(key, out _);

    private sealed record Entry(TValue Value, DateTimeOffset ExpiresAt);
}
