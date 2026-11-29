using Inkarr.Domain.Books;

namespace Inkarr.Domain.Scoring;

public sealed record ReleaseTarget(
    string Title,
    IReadOnlyList<string> Authors,
    string Language,
    EbookFormat PreferredFormat,
    bool RequireAuthor = false);
