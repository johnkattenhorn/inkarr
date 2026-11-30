using Inkarr.Domain.Reader;
using Inkarr.Domain.Users;

namespace Inkarr.Domain.Tests;

internal sealed class ReadingProgressTests
{
    [Test]
    public async Task Validates_fraction_cfi_book_key_and_cover_image_schemes()
    {
        var now = new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);
        var uid = UserId.New();

        await Assert.That(ReadingProgress.Create(uid, "", "ol:OL2W", "Dune", "Frank Herbert", null, "epubcfi(/6/2)", 0.25, "Ch 1", now).IsError).IsTrue();
        await Assert.That(ReadingProgress.Create(uid, "ol:OL2W", "ol:OL2W", "Dune", "Frank Herbert", null, "epubcfi(/6/2)", -0.1, "Ch 1", now).IsError).IsTrue();
        await Assert.That(ReadingProgress.Create(uid, "ol:OL2W", "ol:OL2W", "Dune", "Frank Herbert", null, "epubcfi(/6/2)", 1.05, "Ch 1", now).IsError).IsTrue();
        await Assert.That(ReadingProgress.Create(uid, "ol:OL2W", "ol:OL2W", "Dune", "Frank Herbert", null, "epubcfi(/6/2)", double.NaN, "Ch 1", now).IsError).IsTrue();
        await Assert.That(ReadingProgress.Create(uid, "ol:OL2W", "ol:OL2W", "Dune", "Frank Herbert", null, new string('a', 513), 0.2, "Ch 1", now).IsError).IsTrue();
        await Assert.That(ReadingProgress.Create(uid, "ol:OL2W", "ol:OL2W", "Dune", "Frank Herbert", "javascript:alert(1)", "epubcfi(/6/2)", 0.2, "Ch 1", now).IsError).IsTrue();
        await Assert.That(ReadingProgress.Create(uid, "ol:OL2W", "ol:OL2W", "Dune", "Frank Herbert", "//evil.example/a.png", "epubcfi(/6/2)", 0.2, "Ch 1", now).IsError).IsTrue();

        var ok = ReadingProgress.Create(uid, "ol:OL2W", "ol:OL2W", "Dune\r\n", "Frank Herbert", "https://covers.example.com/dune.jpg", "epubcfi(/6/4!/4/2)", 0.42, "Chapter 2\n", now);
        await Assert.That(ok.IsError).IsFalse();
        await Assert.That(ok.Value.Title).IsEqualTo("Dune");
        await Assert.That(ok.Value.ChapterLabel).IsEqualTo("Chapter 2");
        await Assert.That(ok.Value.CoverImage).IsEqualTo("https://covers.example.com/dune.jpg");
    }
}
