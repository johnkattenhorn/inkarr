using Inkarr.Domain.Books;

namespace Inkarr.Features.Catalog;

public sealed record CatalogBookDto(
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
    string Provider,
    BookStatusBadge? Status)
{
    public static CatalogBookDto From(CatalogBook book, BookStatusBadge? status) => new(
        book.Ref,
        book.Title,
        book.Subtitle,
        book.Authors,
        book.Series,
        book.Isbn13,
        book.Isbn10,
        book.Pages,
        book.ReleaseDate,
        book.Language,
        book.Publisher,
        book.Description,
        book.Genres,
        book.CoverUrl,
        book.CoverSmallUrl,
        book.Rating,
        book.SourceUrl,
        book.Provider,
        status);
}
