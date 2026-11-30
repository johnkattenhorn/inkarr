using Inkarr.Domain.Files;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;

namespace Inkarr.Domain.Tests;

internal sealed class SmtpSettingsTests
{
    [Test]
    public async Task Validates_host_port_security_mode_email_and_attachment_limits()
    {
        var now = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
        var s = SmtpSettings.CreateDefault(now);

        await Assert.That(s.Update(true, "", 587, "StartTls", "", null, "inkarr@example.com", "Inkarr", 45, now).IsError).IsTrue();
        await Assert.That(s.Update(true, "smtp.example.com\r\n", 587, "StartTls", "", null, "inkarr@example.com", "Inkarr", 45, now).IsError).IsTrue();
        await Assert.That(s.Update(true, "smtp.example.com", 70000, "StartTls", "", null, "inkarr@example.com", "Inkarr", 45, now).IsError).IsTrue();
        await Assert.That(s.Update(true, "smtp.example.com", 587, "InvalidMode", "", null, "inkarr@example.com", "Inkarr", 45, now).IsError).IsTrue();
        await Assert.That(s.Update(true, "smtp.example.com", 587, "StartTls", "", null, "not-an-email", "Inkarr", 45, now).IsError).IsTrue();
        await Assert.That(s.Update(true, "smtp.example.com", 587, "StartTls", "", null, "inkarr@example.com", "Inkarr", 51, now).IsError).IsTrue();

        var ok = s.Update(true, "smtp.example.com", 587, "StartTls", "mailer", "enc-pass", "inkarr@example.com", "Inkarr\r\nLibrary", 40, now);
        await Assert.That(ok.IsError).IsFalse();
        await Assert.That(s.FromName).IsEqualTo("InkarrLibrary");
        await Assert.That(s.MaxAttachmentMb).IsEqualTo(40);
    }

    [Test]
    [Arguments("Dune.epub", true)]
    [Arguments("Manual.PDF", true)]
    [Arguments("Legacy.mobi", false)]
    [Arguments("Legacy.azw3", false)]
    [Arguments("Comic.cbz", false)]
    public async Task Kindle_extension_allowlist_only_permits_epub_and_pdf(string path, bool expected)
    {
        await Assert.That(SmtpSettings.IsKindleCompatibleExtension(path)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("reader@kindle.com", true)]
    [Arguments("foo@bar.", false)]
    [Arguments("foo@.bar", false)]
    [Arguments("a,b@c.com", false)]
    [Arguments("Name<a@b.com>", false)]
    [Arguments("reader@kindle.com\r\n", false)]
    [Arguments("a..b@kindle.com", false)]
    public async Task Strict_email_validation_rejects_malformed_and_injected_addresses(string address, bool expected)
    {
        var now = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);
        var profile = UserReaderProfile.Create(UserId.New(), now);

        await Assert.That(SmtpSettings.IsValidEmailAddress(address)).IsEqualTo(expected);
        await Assert.That(profile.UpdateKindle(address, true, now).IsError).IsEqualTo(!expected);
    }

    [Test]
    public async Task Kindle_magic_byte_check_validates_epub_and_pdf_headers()
    {
        await Assert.That(SafeFilePath.HasValidKindleMagicBytes("PK\u0003\u0004content"u8, "book.epub")).IsTrue();
        await Assert.That(SafeFilePath.HasValidKindleMagicBytes("plain text"u8, "book.epub")).IsFalse();
        await Assert.That(SafeFilePath.HasValidKindleMagicBytes("%PDF-1.7\n"u8, "manual.pdf")).IsTrue();
        await Assert.That(SafeFilePath.HasValidKindleMagicBytes("PK\u0003\u0004zip"u8, "manual.pdf")).IsFalse();
    }
}
