using ErrorOr;
using Inkarr.Domain.Settings;

namespace Inkarr.Domain.Users;

public sealed class UserReaderProfile
{
    private UserReaderProfile()
    {
    }

    public UserId UserId { get; private set; }
    public string? OpdsTokenHash { get; private set; }
    public DateTimeOffset? OpdsTokenCreatedAt { get; private set; }
    public string? KindleEmail { get; private set; }
    public bool AutoSendToKindle { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool HasOpdsToken => !string.IsNullOrEmpty(OpdsTokenHash);

    public static UserReaderProfile Create(UserId userId, DateTimeOffset now) =>
        new()
        {
            UserId = userId,
            UpdatedAt = now,
        };

    public ErrorOr<Success> SetOpdsTokenHash(string sha256Hex, DateTimeOffset now)
    {
        var trimmed = sha256Hex.Trim();
        if (trimmed.Length != 64)
        {
            return Error.Validation("profile.invalid_opds_hash", "OPDS token hash must be a 64-character SHA-256 hex digest.");
        }

        OpdsTokenHash = trimmed;
        OpdsTokenCreatedAt = now;
        UpdatedAt = now;
        return Result.Success;
    }

    public void RevokeOpdsToken(DateTimeOffset now)
    {
        OpdsTokenHash = null;
        OpdsTokenCreatedAt = null;
        UpdatedAt = now;
    }

    public ErrorOr<Success> UpdateKindle(string? kindleEmail, bool autoSendToKindle, DateTimeOffset now)
    {
        if (kindleEmail is not null && kindleEmail.Any(static ch => char.IsControl(ch)))
        {
            return Error.Validation("profile.invalid_kindle_email", "Enter a valid Kindle delivery email address.");
        }

        var clean = string.IsNullOrWhiteSpace(kindleEmail) ? null : kindleEmail.Trim();
        if (clean is not null && !SmtpSettings.IsValidEmailAddress(clean))
        {
            return Error.Validation("profile.invalid_kindle_email", "Enter a valid Kindle delivery email address.");
        }

        KindleEmail = clean;
        AutoSendToKindle = clean is not null && autoSendToKindle;
        UpdatedAt = now;
        return Result.Success;
    }
}
