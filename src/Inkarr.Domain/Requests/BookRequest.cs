using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Users;

namespace Inkarr.Domain.Requests;

public sealed class BookRequest
{
    private BookRequest()
    {
    }

    private BookRequest(
        RequestId id,
        BookRef bookRef,
        string title,
        string primaryAuthor,
        EbookFormat preferredFormat,
        UserId requestedBy,
        RequestStatus status,
        DateTimeOffset now)
    {
        Id = id;
        BookRef = bookRef;
        Title = title;
        PrimaryAuthor = primaryAuthor;
        PreferredFormat = preferredFormat;
        RequestedBy = requestedBy;
        Status = status;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public RequestId Id { get; private set; }
    public BookRef BookRef { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string PrimaryAuthor { get; private set; } = string.Empty;
    public EbookFormat PreferredFormat { get; private set; }
    public RequestStatus Status { get; private set; }
    public UserId RequestedBy { get; private set; }
    public UserId? DecidedBy { get; private set; }
    public double Progress { get; private set; }
    public string? MessageCode { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ErrorOr<BookRequest> Create(
        BookRef bookRef,
        string title,
        string primaryAuthor,
        EbookFormat preferredFormat,
        UserId requestedBy,
        bool autoApprove,
        DateTimeOffset now)
    {
        var cleanTitle = title.Trim();
        var cleanAuthor = primaryAuthor.Trim();
        if (cleanTitle.Length == 0)
        {
            return Error.Validation("request.title_required", "Book title is required.");
        }

        var status = autoApprove ? RequestStatus.Searching : RequestStatus.Pending;
        var request = new BookRequest(
            RequestId.New(),
            bookRef,
            cleanTitle,
            cleanAuthor,
            preferredFormat,
            requestedBy,
            status,
            now);

        if (autoApprove)
        {
            request.DecidedBy = requestedBy;
        }

        return request;
    }

    public ErrorOr<Success> Approve(UserId managerId, DateTimeOffset now)
    {
        if (Status is RequestStatus.Downloading or RequestStatus.Processing or RequestStatus.Available)
        {
            return Error.Conflict("request.already_active", "Request is already downloading or available.");
        }

        Status = RequestStatus.Searching;
        DecidedBy = managerId;
        MessageCode = null;
        UpdatedAt = now;
        return Result.Success;
    }

    public ErrorOr<Success> Decline(UserId managerId, DateTimeOffset now)
    {
        if (Status is RequestStatus.Available)
        {
            return Error.Conflict("request.already_available", "Available requests cannot be declined.");
        }

        Status = RequestStatus.Declined;
        DecidedBy = managerId;
        UpdatedAt = now;
        return Result.Success;
    }
}
