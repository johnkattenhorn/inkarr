namespace Inkarr.Domain.Books;

public sealed record CatalogBook(
    BookRef Ref,
    string Title,
    string? Subtitle,
    IReadOnlyList<string> Authors,
    IReadOnlyList<BookSeriesEntry> Series,
    string? Isbn13,
    string? Isbn10,
    int? Pages,
    string? ReleaseDate,
    string? Language,
    string? Publisher,
    string? Description,
    IReadOnlyList<string> Genres,
    Uri? CoverUrl,
    Uri? CoverSmallUrl,
    double? Rating,
    Uri? SourceUrl,
    string Provider);
