using Inkarr.Domain.Users;

namespace Inkarr.Domain.Tests;

internal sealed class UserReaderProfileTests
{
    [Test]
    public async Task Sets_and_revokes_opds_token_hash_with_length_validation()
    {
        var now = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
        var profile = UserReaderProfile.Create(UserId.New(), now);
        await Assert.That(profile.HasOpdsToken).IsFalse();

        var bad = profile.SetOpdsTokenHash("too-short", now);
        await Assert.That(bad.IsError).IsTrue();

        var validHash = new string('a', 64);
        var ok = profile.SetOpdsTokenHash(validHash, now);
        await Assert.That(ok.IsError).IsFalse();
        await Assert.That(profile.HasOpdsToken).IsTrue();
        await Assert.That(profile.OpdsTokenCreatedAt).IsEqualTo(now);

        profile.RevokeOpdsToken(now.AddMinutes(5));
        await Assert.That(profile.HasOpdsToken).IsFalse();
        await Assert.That(profile.OpdsTokenHash).IsNull();
    }

    [Test]
    public async Task Validates_kindle_email_and_clears_auto_send_when_email_removed()
    {
        var now = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
        var profile = UserReaderProfile.Create(UserId.New(), now);

        var bad = profile.UpdateKindle("not-an-email", autoSendToKindle: true, now);
        await Assert.That(bad.IsError).IsTrue();

        var ok = profile.UpdateKindle("reader@kindle.com", autoSendToKindle: true, now);
        await Assert.That(ok.IsError).IsFalse();
        await Assert.That(profile.KindleEmail).IsEqualTo("reader@kindle.com");
        await Assert.That(profile.AutoSendToKindle).IsTrue();

        var cleared = profile.UpdateKindle("", autoSendToKindle: true, now.AddMinutes(1));
        await Assert.That(cleared.IsError).IsFalse();
        await Assert.That(profile.KindleEmail).IsNull();
        await Assert.That(profile.AutoSendToKindle).IsFalse();
    }
}
