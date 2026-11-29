using ErrorOr;

namespace Inkarr.Domain.Users;

public sealed class InviteLink
{
    private InviteLink()
    {
    }

    private InviteLink(
        InviteId id,
        string tokenHash,
        string label,
        UserId createdBy,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        int? maxUses)
    {
        Id = id;
        TokenHash = tokenHash;
        Label = label;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        MaxUses = maxUses;
    }

    public InviteId Id { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public string Label { get; private set; } = string.Empty;
    public UserId CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int? MaxUses { get; private set; }
    public int UsesCount { get; private set; }
    public bool IsRevoked { get; private set; }

    public static ErrorOr<InviteLink> Create(
        string tokenHash,
        string? label,
        UserId createdBy,
        int expiresInDays,
        int? maxUses,
        DateTimeOffset now)
    {
        if (expiresInDays is < 1 or > 30)
        {
            return Error.Validation("invite.invalid_expiry", "Invite expiry must be between 1 and 30 days.");
        }

        if (maxUses is <= 0 or > 100)
        {
            return Error.Validation("invite.invalid_max_uses", "Max uses must be between 1 and 100, or omitted for unlimited.");
        }

        var cleanLabel = string.IsNullOrWhiteSpace(label) ? string.Empty : label.Trim();
        if (cleanLabel.Length > 80)
        {
            return Error.Validation("invite.label_too_long", "Invite label must be at most 80 characters.");
        }

        return new InviteLink(
            InviteId.New(),
            tokenHash,
            cleanLabel,
            createdBy,
            now,
            now.AddDays(expiresInDays),
            maxUses);
    }

    public bool IsUsable(DateTimeOffset now) =>
        !IsRevoked && ExpiresAt > now && (MaxUses is null || UsesCount < MaxUses.Value);

    public ErrorOr<Success> Redeem(DateTimeOffset now)
    {
        if (IsRevoked)
        {
            return Error.Validation("invite.revoked", "This invite link has been revoked.");
        }

        if (ExpiresAt <= now)
        {
            return Error.Validation("invite.expired", "This invite link has expired.");
        }

        if (MaxUses is not null && UsesCount >= MaxUses.Value)
        {
            return Error.Validation("invite.exhausted", "This invite link has reached its usage limit.");
        }

        UsesCount++;
        return Result.Success;
    }

    public void Revoke() => IsRevoked = true;
}
