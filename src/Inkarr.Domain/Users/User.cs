using ErrorOr;
using Inkarr.Domain.Books;

namespace Inkarr.Domain.Users;

public sealed class User
{
    private User()
    {
    }

    private User(
        UserId id,
        string username,
        string? email,
        UserRole role,
        bool canRequest,
        bool autoApprove,
        bool manageRequests,
        DateTimeOffset createdAt)
    {
        Id = id;
        Username = username;
        NormalizedUsername = username.ToUpperInvariant();
        Email = email;
        NormalizedEmail = email?.ToUpperInvariant();
        Role = role;
        CanRequest = canRequest;
        AutoApprove = autoApprove;
        ManageRequests = manageRequests;
        PreferredFormat = EbookFormat.Epub;
        CreatedAt = createdAt;
    }

    public UserId Id { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string NormalizedUsername { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? NormalizedEmail { get; private set; }
    public UserRole Role { get; private set; }
    public bool CanRequest { get; private set; }
    public bool AutoApprove { get; private set; }
    public bool ManageRequests { get; private set; }
    public EbookFormat PreferredFormat { get; private set; }
    public string? PasswordHash { get; private set; }
    public string? OidcSubject { get; private set; }
    public bool IsDisabled { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? LastLoginAt { get; private set; }

    public bool IsAdmin => Role is UserRole.Admin or UserRole.Owner;
    public bool EffectiveCanRequest => IsAdmin || CanRequest;
    public bool EffectiveAutoApprove => IsAdmin || AutoApprove;
    public bool EffectiveManageRequests => IsAdmin || ManageRequests;

    public static ErrorOr<User> CreateOwner(string username, string? email, string passwordHash, DateTimeOffset now) =>
        CreateCore(username, email, passwordHash, UserRole.Owner, canRequest: true, autoApprove: true, manageRequests: true, now);

    public static ErrorOr<User> CreateMember(
        string username,
        string? email,
        string passwordHash,
        bool canRequest,
        bool autoApprove,
        bool manageRequests,
        DateTimeOffset now) =>
        CreateCore(username, email, passwordHash, UserRole.User, canRequest, autoApprove, manageRequests, now);

    public ErrorOr<Success> UpdateAccess(
        UserRole role,
        bool canRequest,
        bool autoApprove,
        bool manageRequests,
        bool isDisabled)
    {
        if (Role == UserRole.Owner)
        {
            if (role != UserRole.Owner)
            {
                return Error.Validation("user.owner_immutable", "The owner role cannot be changed.");
            }

            if (isDisabled)
            {
                return Error.Validation("user.owner_cannot_disable", "The owner account cannot be disabled.");
            }

            return Result.Success;
        }

        if (role == UserRole.Owner)
        {
            return Error.Validation("user.single_owner", "Only one owner account is allowed.");
        }

        Role = role;
        CanRequest = canRequest;
        AutoApprove = autoApprove;
        ManageRequests = manageRequests;
        IsDisabled = isDisabled;
        return Result.Success;
    }

    public void LinkOidcSubject(string subject) => OidcSubject = subject.Trim();

    public void SetPreferredFormat(EbookFormat format) => PreferredFormat = format;

    public void RecordLogin(DateTimeOffset now) => LastLoginAt = now;

    private static ErrorOr<User> CreateCore(
        string username,
        string? email,
        string passwordHash,
        UserRole role,
        bool canRequest,
        bool autoApprove,
        bool manageRequests,
        DateTimeOffset now)
    {
        var trimmed = username.Trim();
        if (trimmed.Length is < 2 or > 64)
        {
            return Error.Validation("user.username_length", "Username must be between 2 and 64 characters.");
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            return Error.Validation("user.password_required", "A password hash is required.");
        }

        return new User(
            UserId.New(),
            trimmed,
            string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            role,
            canRequest,
            autoApprove,
            manageRequests,
            now)
        {
            PasswordHash = passwordHash,
        };
    }
}
