namespace Inkarr.Domain.Users;

public sealed class UserSession
{
    private UserSession()
    {
    }

    private UserSession(SessionId id, UserId userId, string tokenHash, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        Id = id;
        UserId = userId;
        TokenHash = tokenHash;
        CreatedAt = now;
        LastSeenAt = now;
        ExpiresAt = expiresAt;
    }

    public SessionId Id { get; private set; }
    public UserId UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public static UserSession Create(UserId userId, string tokenHash, TimeSpan lifetime, DateTimeOffset now) =>
        new(SessionId.New(), userId, tokenHash, now, now.Add(lifetime));

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    public bool TrySlide(TimeSpan lifetime, DateTimeOffset now)
    {
        if (ExpiresAt - now >= lifetime - TimeSpan.FromDays(1))
        {
            return false;
        }

        LastSeenAt = now;
        ExpiresAt = now.Add(lifetime);
        return true;
    }
}
