using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;

namespace Inkarr.Domain.Reader;

public sealed class ReadingProgress
{
    public const int MaxBookKeyLength = 200;
    public const int MaxTitleLength = 300;
    public const int MaxAuthorLength = 200;
    public const int MaxCoverImageLength = 1000;
    public const int MaxCfiLength = 512;
    public const int MaxChapterLabelLength = 256;

    private ReadingProgress()
    {
    }

    public UserId UserId { get; private set; }
    public string BookKey { get; private set; } = string.Empty;
    public string BookRef { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string PrimaryAuthor { get; private set; } = string.Empty;
    public string? CoverImage { get; private set; }
    public string Cfi { get; private set; } = string.Empty;
    public double Fraction { get; private set; }
    public string? ChapterLabel { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ErrorOr<ReadingProgress> Create(
        UserId userId,
        string bookKey,
        string bookRef,
        string title,
        string primaryAuthor,
        string? coverImage,
        string cfi,
        double fraction,
        string? chapterLabel,
        DateTimeOffset now)
    {
        var cleanKey = NormalizeBookKey(bookKey);
        if (cleanKey is null)
        {
            return Error.Validation("reader.invalid_book_key", "A valid book key is required.");
        }

        var entity = new ReadingProgress
        {
            UserId = userId,
            BookKey = cleanKey,
        };

        var updated = entity.Update(bookRef, title, primaryAuthor, coverImage, cfi, fraction, chapterLabel, now);
        return updated.IsError ? updated.Errors : entity;
    }

    public static string? NormalizeBookKey(string? bookKey)
    {
        if (string.IsNullOrWhiteSpace(bookKey) || bookKey.Any(static ch => char.IsControl(ch)))
        {
            return null;
        }

        var trimmed = bookKey.Trim();
        return trimmed.Length is < 1 or > MaxBookKeyLength ? null : trimmed;
    }

    public ErrorOr<Success> Update(
        string bookRef,
        string title,
        string primaryAuthor,
        string? coverImage,
        string cfi,
        double fraction,
        string? chapterLabel,
        DateTimeOffset now)
    {
        var cleanRef = NormalizeBookKey(bookRef);
        if (cleanRef is null || !Books.BookRef.TryFrom(cleanRef, out _))
        {
            return Error.Validation("reader.invalid_book_ref", "A valid book reference is required.");
        }

        if (double.IsNaN(fraction) || double.IsInfinity(fraction) || fraction is < 0d or > 1d)
        {
            return Error.Validation("reader.invalid_fraction", "Reading progress fraction must be between 0 and 1.");
        }

        if (cfi.Any(static ch => char.IsControl(ch)))
        {
            return Error.Validation("reader.invalid_cfi", "Reading location contains invalid characters.");
        }

        var cleanCfi = cfi.Trim();
        if (cleanCfi.Length > MaxCfiLength)
        {
            return Error.Validation("reader.cfi_too_long", "Reading location exceeds the maximum allowed length.");
        }

        var sanitizedCover = ValidateCoverImage(coverImage);
        if (sanitizedCover.IsError)
        {
            return sanitizedCover.Errors;
        }

        BookRef = cleanRef;
        Title = Truncate(SmtpSettings.SanitizeSingleLine(title, "Untitled"), MaxTitleLength);
        PrimaryAuthor = Truncate(SmtpSettings.SanitizeSingleLine(primaryAuthor, string.Empty), MaxAuthorLength);
        CoverImage = sanitizedCover.Value;
        Cfi = cleanCfi;
        Fraction = fraction;
        ChapterLabel = string.IsNullOrWhiteSpace(chapterLabel)
            ? null
            : Truncate(SmtpSettings.SanitizeSingleLine(chapterLabel, string.Empty), MaxChapterLabelLength);
        UpdatedAt = now;
        return Result.Success;
    }

    private static ErrorOr<string?> ValidateCoverImage(string? coverImage)
    {
        if (string.IsNullOrWhiteSpace(coverImage))
        {
            return (string?)null;
        }

        if (coverImage.Any(static ch => char.IsControl(ch)))
        {
            return Error.Validation("reader.invalid_cover_url", "Cover URL is invalid.");
        }

        var trimmed = coverImage.Trim();
        if (trimmed.Length > MaxCoverImageLength)
        {
            return Error.Validation("reader.invalid_cover_url", "Cover URL exceeds maximum length.");
        }

        if (trimmed.StartsWith('/') && !trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return trimmed;
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            return trimmed;
        }

        return Error.Validation("reader.invalid_cover_url", "Cover URL must be an HTTP(S) or root-relative URL.");
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
