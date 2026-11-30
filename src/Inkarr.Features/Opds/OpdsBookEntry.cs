namespace Inkarr.Features.Opds;

public sealed record OpdsBookEntry(
    string Key,
    string Title,
    string Author,
    DateTimeOffset UpdatedAt,
    string ContentType,
    long FileSizeBytes,
    string? Summary);
