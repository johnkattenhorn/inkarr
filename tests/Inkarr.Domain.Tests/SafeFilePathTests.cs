using Inkarr.Domain.Files;

namespace Inkarr.Domain.Tests;

internal sealed class SafeFilePathTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "inkarr-safe-root");

    [Test]
    [Arguments("Andy Weir/Project Hail Mary.epub")]
    [Arguments("Dune.kepub")]
    [Arguments("nested/deep/Guide.pdf")]
    [Arguments("Classic.azw3")]
    public async Task Allows_valid_ebook_paths_inside_root(string relativePath)
    {
        var result = SafeFilePath.ResolveWithinRoot(Root, relativePath);

        await Assert.That(result.IsError).IsFalse();
        await Assert.That(result.Value.StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar, StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    [Arguments("../secret.epub")]
    [Arguments("sub/../../secret.epub")]
    [Arguments("../inkarr-safe-root2/book.epub")]
    [Arguments("/etc/passwd")]
    [Arguments("evil\0.epub")]
    [Arguments("malware.exe")]
    [Arguments("inkarr.db")]
    public async Task Rejects_path_traversal_and_non_ebook_extensions(string candidate)
    {
        var result = SafeFilePath.ResolveWithinRoot(Root, candidate);

        await Assert.That(result.IsError).IsTrue();
    }

    [Test]
    [Arguments("../../etc", "../passwd", ".epub")]
    [Arguments("Author: With/Slashes*", "Book? <Title>", "EPUB")]
    [Arguments("...", "..", ".pdf")]
    public async Task BuildImportTarget_sanitizes_untrusted_author_and_title_within_root(
        string author,
        string title,
        string extension)
    {
        var result = SafeFilePath.BuildImportTarget(Root, author, title, extension);

        await Assert.That(result.IsError).IsFalse();
        await Assert.That(result.Value.StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar, StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Value).DoesNotContain("..");
    }

    [Test]
    [Arguments(".exe")]
    [Arguments(".mp3")]
    [Arguments(".m4b")]
    public async Task BuildImportTarget_rejects_non_ebook_extensions(string extension)
    {
        var result = SafeFilePath.BuildImportTarget(Root, "Frank Herbert", "Dune", extension);

        await Assert.That(result.IsError).IsTrue();
    }

    [Test]
    [Arguments("Dune.epub", "application/epub+zip", "EPUB")]
    [Arguments("Dune.kepub", "application/epub+zip", "KEPUB")]
    [Arguments("Guide.pdf", "application/pdf", "PDF")]
    [Arguments("Book.azw3", "application/vnd.amazon.ebook", "AZW3")]
    [Arguments("Book.mobi", "application/x-mobipocket-ebook", "MOBI")]
    public async Task Resolves_expected_content_type_and_format_label(
        string fileName,
        string expectedMime,
        string expectedFormat)
    {
        await Assert.That(SafeFilePath.GetContentType(fileName)).IsEqualTo(expectedMime);
        await Assert.That(SafeFilePath.GetFormatLabel(fileName)).IsEqualTo(expectedFormat);
    }

    [Test]
    public async Task BuildDownloadFileName_formats_and_sanitizes_title_and_author()
    {
        var clean = SafeFilePath.BuildDownloadFileName("Dune: Messiah", "Frank/Herbert", "/ebooks/Dune.EPUB");
        await Assert.That(clean).IsEqualTo("Dune  Messiah - Frank Herbert.epub");
        await Assert.That(clean).DoesNotContain("/");
        await Assert.That(clean).DoesNotContain("..");
    }
}
