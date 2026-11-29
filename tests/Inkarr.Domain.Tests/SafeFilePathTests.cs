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
}
