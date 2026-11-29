namespace Inkarr.Infrastructure.Library;

public sealed record LibraryItem(
    string Id,
    string Title,
    string Author,
    string? Isbn13,
    string? FilePath,
    string? ReadLink);
