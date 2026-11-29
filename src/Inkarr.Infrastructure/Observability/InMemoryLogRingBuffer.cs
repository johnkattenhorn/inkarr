using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Inkarr.Infrastructure.Observability;

public sealed partial class InMemoryLogRingBuffer
{
    private const int Capacity = 500;
    private readonly ConcurrentQueue<LogEntryDto> _entries = new();

    public void Add(DateTimeOffset timestamp, string level, string category, string message)
    {
        var sanitized = Redact(message);
        _entries.Enqueue(new LogEntryDto(timestamp, level, category, sanitized));
        while (_entries.Count > Capacity)
        {
            _entries.TryDequeue(out _);
        }
    }

    public IReadOnlyList<LogEntryDto> GetRecent(string? levelFilter = null, int limit = 200)
    {
        var clamped = Math.Clamp(limit, 1, Capacity);
        var items = _entries.ToArray();
        Array.Reverse(items);

        if (string.IsNullOrWhiteSpace(levelFilter))
        {
            return [.. items.Take(clamped)];
        }

        var wanted = levelFilter.Trim();
        return [.. items.Where(e => string.Equals(e.Level, wanted, StringComparison.OrdinalIgnoreCase)).Take(clamped)];
    }

    public static string Redact(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var result = BearerPattern().Replace(input, "Bearer [REDACTED]");
        result = QuerySecretPattern().Replace(result, "$1=[REDACTED]");
        result = DiscordWebhookPattern().Replace(result, "/api/webhooks/[REDACTED]");
        return result;
    }

    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"(?<k>apikey|api_key|token|password|secret)=[^&\s""]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex QuerySecretPattern();

    [GeneratedRegex(@"/api/webhooks/\d+/[A-Za-z0-9_\-]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex DiscordWebhookPattern();
}
