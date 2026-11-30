using Inkarr.Domain.Settings;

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
}
