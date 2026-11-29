using Inkarr.Domain.Users;

namespace Inkarr.Domain.Tests;

internal sealed class InviteLinkTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Single_use_invite_succeeds_once_then_rejects_second_redemption()
    {
        var invite = InviteLink.Create("hash123", "Friend", UserId.New(), expiresInDays: 7, maxUses: 1, Now).Value;

        var first = invite.Redeem(Now.AddHours(1));
        var second = invite.Redeem(Now.AddHours(2));

        await Assert.That(first.IsError).IsFalse();
        await Assert.That(second.IsError).IsTrue();
        await Assert.That(second.FirstError.Code).IsEqualTo("invite.exhausted");
    }

    [Test]
    public async Task Expired_or_revoked_invite_cannot_be_redeemed()
    {
        var expired = InviteLink.Create("hash1", null, UserId.New(), expiresInDays: 1, maxUses: 5, Now).Value;
        var revoked = InviteLink.Create("hash2", null, UserId.New(), expiresInDays: 7, maxUses: 5, Now).Value;
        revoked.Revoke();

        var expiredResult = expired.Redeem(Now.AddDays(2));
        var revokedResult = revoked.Redeem(Now.AddMinutes(5));

        await Assert.That(expiredResult.FirstError.Code).IsEqualTo("invite.expired");
        await Assert.That(revokedResult.FirstError.Code).IsEqualTo("invite.revoked");
    }

    [Test]
    public async Task Owner_role_cannot_be_demoted_or_disabled()
    {
        var owner = User.CreateOwner("owner", null, "hash", Now).Value;

        var demote = owner.UpdateAccess(UserRole.Admin, true, true, true, isDisabled: false);
        var disable = owner.UpdateAccess(UserRole.Owner, true, true, true, isDisabled: true);

        await Assert.That(demote.IsError).IsTrue();
        await Assert.That(disable.IsError).IsTrue();
    }
}
