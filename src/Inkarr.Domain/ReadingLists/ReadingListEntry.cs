using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;

namespace Inkarr.Domain.ReadingLists;

public sealed class ReadingListEntry
{
    private ReadingListEntry()
    {
    }

    public ReadingListEntryId Id { get; private set; }
    public UserId UserId { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public string ExternalId { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string PrimaryAuthor { get; private set; } = string.Empty;
    public string? Isbn13 { get; private set; }
    public BookRef? MatchedBookRef { get; private set; }
    public RequestId? RequestId { get; private set; }
    public DateTimeOffset LastSyncedAt { get; private set; }

    public static ErrorOr<ReadingListEntry> Create(
        UserId userId,
        string source,
        string externalId,
        string title,
        string primaryAuthor,
        string? isbn13,
        BookRef? matchedBookRef,
        DateTimeOffset now)
    {
        var cleanSource = source.Trim().ToUpperInvariant() switch
        {
            "HARDCOVER" => "Hardcover",
            "GOODREADS" => "Goodreads",
            _ => string.Empty,
        };
        if (cleanSource.Length == 0)
        {
            return Error.Validation("reading_list.invalid_source", "Source must be Hardcover or Goodreads.");
        }

        var cleanTitle = title.Trim();
        if (cleanTitle.Length == 0)
        {
            return Error.Validation("reading_list.title_required", "Book title is required.");
        }

        return new ReadingListEntry
        {
            Id = ReadingListEntryId.New(),
            UserId = userId,
            Source = cleanSource,
            ExternalId = externalId.Trim(),
            Title = cleanTitle,
            PrimaryAuthor = primaryAuthor.Trim(),
            Isbn13 = string.IsNullOrWhiteSpace(isbn13) ? null : isbn13.Trim(),
            MatchedBookRef = matchedBookRef,
            LastSyncedAt = now,
        };
    }

    public void UpdateSync(string title, string author, string? isbn13, BookRef? matchedRef, DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            Title = title.Trim();
        }

        if (!string.IsNullOrWhiteSpace(author))
        {
            PrimaryAuthor = author.Trim();
        }

        if (!string.IsNullOrWhiteSpace(isbn13))
        {
            Isbn13 = isbn13.Trim();
        }

        if (matchedRef is not null)
        {
            MatchedBookRef = matchedRef;
        }

        LastSyncedAt = now;
    }

    public void LinkRequest(BookRef? bookRef, RequestId requestId, DateTimeOffset now)
    {
        if (bookRef is not null)
        {
            MatchedBookRef = bookRef;
        }

        RequestId = requestId;
        LastSyncedAt = now;
    }
}
