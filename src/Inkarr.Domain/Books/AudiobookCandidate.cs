namespace Inkarr.Domain.Books;

public sealed record AudiobookCandidate(
    string Asin,
    string Title,
    IReadOnlyList<string> Authors,
    IReadOnlyList<string> Narrators,
    int RuntimeMinutes,
    bool Abridged,
    string? CoverImage,
    string? StatusState,
    string? AbsItemId,
    double? Progress);
