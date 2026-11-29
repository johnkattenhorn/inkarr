using System.Collections.Frozen;
using ErrorOr;

namespace Inkarr.Domain.Files;

public static class SafeFilePath
{
    private static readonly FrozenSet<string> AllowedEbookExtensions = FrozenSet.ToFrozenSet(
        [".epub", ".kepub", ".azw3", ".mobi", ".pdf", ".cbz", ".cbr"],
        StringComparer.OrdinalIgnoreCase);

    public static ErrorOr<string> ResolveWithinRoot(string rootDirectory, string candidatePath)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || string.IsNullOrWhiteSpace(candidatePath))
        {
            return Error.Validation("file.invalid_path", "File path is required.");
        }

        if (candidatePath.Contains('\0', StringComparison.Ordinal))
        {
            return Error.Validation("file.invalid_path", "File path contains invalid characters.");
        }

        var fullRoot = Path.GetFullPath(rootDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var combined = Path.IsPathRooted(candidatePath)
            ? Path.GetFullPath(candidatePath)
            : Path.GetFullPath(Path.Combine(fullRoot, candidatePath));

        var prefix = fullRoot + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(prefix, StringComparison.Ordinal))
        {
            return Error.Forbidden("file.outside_library", "Path escapes the configured library directory.");
        }

        var ext = Path.GetExtension(combined);
        if (!AllowedEbookExtensions.Contains(ext))
        {
            return Error.Forbidden("file.unsupported_extension", "Only eBook file formats can be served.");
        }

        return combined;
    }

    public static bool IsEbookExtension(string filePath) =>
        AllowedEbookExtensions.Contains(Path.GetExtension(filePath));
}
