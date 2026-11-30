namespace Inkarr.Infrastructure.Security;

public sealed class InMemoryRateLimiter(TimeProvider clock) : IRateLimiter
{
    private const int PruneThreshold = 1024;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public bool IsBlocked(string bucket, string key, int maxAttempts, TimeSpan window)
    {
        var composite = $"{bucket}:{key}";
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            if (!_entries.TryGetValue(composite, out var entry))
            {
                return false;
            }

            if (now >= entry.ExpiresAt || now - entry.WindowStart >= window)
            {
                _entries.Remove(composite);
                return false;
            }

            return entry.Count >= maxAttempts;
        }
    }

    public void RecordAttempt(string bucket, string key, TimeSpan window)
    {
        var composite = $"{bucket}:{key}";
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            PruneIfNeeded(now);
            if (!_entries.TryGetValue(composite, out var entry) || now >= entry.ExpiresAt || now - entry.WindowStart >= window)
            {
                _entries[composite] = new Entry(1, now, now + window);
            }
            else
            {
                _entries[composite] = entry with { Count = entry.Count + 1 };
            }
        }
    }

    public bool TryConsume(string bucket, string key, int maxAttempts, TimeSpan window)
    {
        var composite = $"{bucket}:{key}";
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            PruneIfNeeded(now);
            if (!_entries.TryGetValue(composite, out var entry) || now >= entry.ExpiresAt || now - entry.WindowStart >= window)
            {
                _entries[composite] = new Entry(1, now, now + window);
                return true;
            }

            if (entry.Count >= maxAttempts)
            {
                return false;
            }

            _entries[composite] = entry with { Count = entry.Count + 1 };
            return true;
        }
    }

    public void Reset(string bucket, string key)
    {
        var composite = $"{bucket}:{key}";
        lock (_lock)
        {
            _entries.Remove(composite);
        }
    }

    private void PruneIfNeeded(DateTimeOffset now)
    {
        if (_entries.Count < PruneThreshold)
        {
            return;
        }

        List<string> expired = [];
        foreach (var pair in _entries)
        {
            if (now >= pair.Value.ExpiresAt)
            {
                expired.Add(pair.Key);
            }
        }

        foreach (var key in expired)
        {
            _entries.Remove(key);
        }
    }

    private sealed record Entry(int Count, DateTimeOffset WindowStart, DateTimeOffset ExpiresAt);
}
