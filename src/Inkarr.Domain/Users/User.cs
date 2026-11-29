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
        Email = email;
        Role = role;
        CanRequest = canRequest;
        AutoApprove = autoApprove;
        ManageRequests = manageRequests;
        PreferredFormat = EbookFormat.Epub;
        CreatedAt = createdAt;
    }

    public UserId Id { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string? Email { get; private set; }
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

    public static ErrorOr<User> CreateOwner(string username, string? email, string passwordHash, DateTimeOffset now)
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

        var user = new User(
            UserId.New(),
            trimmed,
            string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            UserRole.Owner,
            canRequest: true,
            autoApprove: true,
            manageRequests: true,
            now)
        {
            PasswordHash = passwordHash,
        };

        return user;
    }

    public void RecordLogin(DateTimeOffset now) => LastLoginAt = now;
}
