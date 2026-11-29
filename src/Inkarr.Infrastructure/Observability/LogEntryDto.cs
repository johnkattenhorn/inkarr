namespace Inkarr.Infrastructure.Observability;

public sealed record LogEntryDto(
    DateTimeOffset Timestamp,
    string Level,
    string Category,
    string Message);
