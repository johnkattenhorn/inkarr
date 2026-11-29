using Inkarr.Domain.Books;
using Inkarr.Domain.ReadingLists;
using Inkarr.Domain.Requests;

namespace Inkarr.Features.ReadingLists;

public sealed record ReadingListEntryDto(
    ReadingListEntryId Id,
    string Source,
    string ExternalId,
    string Title,
    string PrimaryAuthor,
    string? Isbn13,
    BookRef? MatchedBookRef,
    RequestId? RequestId,
    DateTimeOffset LastSyncedAt)
{
    public static ReadingListEntryDto From(ReadingListEntry e) =>
        new(
            e.Id,
            e.Source,
            e.ExternalId,
            e.Title,
            e.PrimaryAuthor,
            e.Isbn13,
            e.MatchedBookRef,
            e.RequestId,
            e.LastSyncedAt);
}
