namespace Inkarr.Domain.ReadingLists;

public sealed record GoodreadsRow(
    string ExternalId,
    string Title,
    string Author,
    string? Isbn13,
    string Shelf);
