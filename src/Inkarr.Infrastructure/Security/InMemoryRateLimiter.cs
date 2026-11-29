namespace Inkarr.Infrastructure.Security;

public sealed class InMemoryRateLimiter(TimeProvider clock) : IRateLimiter
{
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

            if (now - entry.WindowStart >= window)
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
            if (!_entries.TryGetValue(composite, out var entry) || now - entry.WindowStart >= window)
            {
                _entries[composite] = new Entry(1, now);
            }
            else
            {
                _entries[composite] = entry with { Count = entry.Count + 1 };
            }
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

    private sealed record Entry(int Count, DateTimeOffset WindowStart);
}
