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
        string? isbn13,
        string? coverImage,
        EbookFormat preferredFormat,
        UserId requestedBy,
        RequestStatus status,
        DateTimeOffset now)
    {
        Id = id;
        BookRef = bookRef;
        Title = title;
        PrimaryAuthor = primaryAuthor;
        Isbn13 = isbn13;
        CoverImage = coverImage;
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
    public string? Isbn13 { get; private set; }
    public string? CoverImage { get; private set; }
    public EbookFormat PreferredFormat { get; private set; }
    public RequestStatus Status { get; private set; }
    public UserId RequestedBy { get; private set; }
    public UserId? DecidedBy { get; private set; }
    public string? AcquisitionClient { get; private set; }
    public string? AcquisitionRef { get; private set; }
    public double Progress { get; private set; }
    public string? Eta { get; private set; }
    public bool IsStalled { get; private set; }
    public string? MessageCode { get; private set; }
    public string? LibraryItemId { get; private set; }
    public string? LibraryLink { get; private set; }
    public string? ImportedFilePath { get; private set; }
    public DateTimeOffset? LastProgressAt { get; private set; }
    public int RetryCount { get; private set; }
    public DateTimeOffset? NextRetryAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ErrorOr<BookRequest> Create(
        BookRef bookRef,
        string title,
        string primaryAuthor,
        EbookFormat preferredFormat,
        UserId requestedBy,
        bool autoApprove,
        DateTimeOffset now,
        string? isbn13 = null,
        string? coverImage = null)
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
            string.IsNullOrWhiteSpace(isbn13) ? null : isbn13.Trim(),
            string.IsNullOrWhiteSpace(coverImage) ? null : coverImage.Trim(),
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

    public ErrorOr<Success> Reopen(UserId requestedBy, EbookFormat preferredFormat, bool autoApprove, DateTimeOffset now)
    {
        if (Status is not (RequestStatus.Declined or RequestStatus.NotFound or RequestStatus.Failed))
        {
            return Error.Conflict("request.already_requested", "This book already has an active request.");
        }

        RequestedBy = requestedBy;
        PreferredFormat = preferredFormat;
        Status = autoApprove ? RequestStatus.Searching : RequestStatus.Pending;
        DecidedBy = autoApprove ? requestedBy : null;
        AcquisitionClient = null;
        AcquisitionRef = null;
        Progress = 0;
        Eta = null;
        IsStalled = false;
        MessageCode = null;
        RetryCount = 0;
        NextRetryAt = null;
        UpdatedAt = now;
        return Result.Success;
    }

    public ErrorOr<Success> Approve(UserId managerId, DateTimeOffset now)
    {
        if (Status is RequestStatus.Downloading or RequestStatus.Processing or RequestStatus.Available && !IsStalled)
        {
            return Error.Conflict("request.already_active", "Request is already downloading or available.");
        }

        Status = RequestStatus.Searching;
        DecidedBy = managerId;
        MessageCode = null;
        IsStalled = false;
        RetryCount = 0;
        NextRetryAt = null;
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
        NextRetryAt = null;
        UpdatedAt = now;
        return Result.Success;
    }

    public void MarkHandedToClient(string client, string acquisitionRef, DateTimeOffset now, string? messageCode = null)
    {
        Status = RequestStatus.Downloading;
        AcquisitionClient = client;
        AcquisitionRef = acquisitionRef;
        Progress = 0;
        Eta = null;
        IsStalled = false;
        MessageCode = messageCode;
        LastProgressAt = now;
        NextRetryAt = null;
        UpdatedAt = now;
    }

    public void UpdateDownloadProgress(double progress, string? eta, string? messageCode, bool stalled, DateTimeOffset now)
    {
        if (progress > Progress)
        {
            LastProgressAt = now;
        }

        var timedOutStall = LastProgressAt is not null
            && now - LastProgressAt.Value >= TimeSpan.FromMinutes(30)
            && progress <= Progress;

        Progress = Math.Clamp(progress, 0, 100);
        Eta = eta;
        MessageCode = messageCode;
        IsStalled = stalled || timedOutStall;
        UpdatedAt = now;
    }

    public void MarkNotFound(string messageCode, DateTimeOffset now)
    {
        Status = RequestStatus.NotFound;
        Progress = 0;
        Eta = null;
        IsStalled = false;
        MessageCode = messageCode;
        ScheduleNextRetry(now);
        UpdatedAt = now;
    }

    public void MarkFailed(string messageCode, DateTimeOffset now)
    {
        Status = RequestStatus.Failed;
        Progress = 0;
        Eta = null;
        IsStalled = false;
        MessageCode = messageCode;
        ScheduleNextRetry(now);
        UpdatedAt = now;
    }

    public void BeginAutomaticRetry(DateTimeOffset now)
    {
        RetryCount++;
        Status = RequestStatus.Searching;
        NextRetryAt = null;
        IsStalled = false;
        MessageCode = null;
        UpdatedAt = now;
    }

    public void MarkAvailable(string? libraryItemId, string? libraryLink, string? importedFilePath, DateTimeOffset now)
    {
        Status = RequestStatus.Available;
        Progress = 100;
        Eta = null;
        IsStalled = false;
        MessageCode = null;
        NextRetryAt = null;
        LibraryItemId = libraryItemId;
        LibraryLink = libraryLink;
        ImportedFilePath = importedFilePath;
        UpdatedAt = now;
    }

    private void ScheduleNextRetry(DateTimeOffset now)
    {
        NextRetryAt = RetryCount switch
        {
            0 => now.AddHours(1),
            1 => now.AddHours(6),
            2 => now.AddHours(24),
            _ => null,
        };
    }
}
