using Inkarr.Domain.Reader;

namespace Inkarr.Features.Reader;

public sealed record ReadingProgressDto(
    string BookKey,
    string BookRef,
    string Title,
    string PrimaryAuthor,
    string? CoverImage,
    string Cfi,
    double Fraction,
    string? ChapterLabel,
    DateTimeOffset UpdatedAt)
{
    public static ReadingProgressDto From(ReadingProgress entity) =>
        new(
            entity.BookKey,
            entity.BookRef,
            entity.Title,
            entity.PrimaryAuthor,
            entity.CoverImage,
            entity.Cfi,
            entity.Fraction,
            entity.ChapterLabel,
            entity.UpdatedAt);
}
