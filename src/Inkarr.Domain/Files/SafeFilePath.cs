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

    public static ErrorOr<string> BuildImportTarget(string rootDirectory, string author, string title, string extension)
    {
        var safeAuthor = SanitizeSegment(author, "Unknown Author");
        var safeTitle = SanitizeSegment(title, "Untitled");
        var normalizedExt = NormalizeEbookExtension(extension);
        if (normalizedExt is null)
        {
            return Error.Forbidden("file.unsupported_extension", "Only eBook file formats can be imported.");
        }

        var relative = Path.Combine(safeAuthor, safeTitle, safeTitle + normalizedExt);
        return ResolveWithinRoot(rootDirectory, relative);
    }

    private static string? NormalizeEbookExtension(string extension)
    {
        var clean = extension.Trim();
        var withDot = clean.StartsWith('.') ? clean : "." + clean;
        return withDot.ToUpperInvariant() switch
        {
            ".EPUB" => ".epub",
            ".KEPUB" => ".kepub",
            ".AZW3" => ".azw3",
            ".MOBI" => ".mobi",
            ".PDF" => ".pdf",
            ".CBZ" => ".cbz",
            ".CBR" => ".cbr",
            _ => null,
        };
    }

    public static string SanitizeSegment(string value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        Span<char> buffer = stackalloc char[Math.Min(value.Length, 100)];
        var len = 0;
        foreach (var ch in value.Trim())
        {
            if (len >= buffer.Length)
            {
                break;
            }

            if (char.IsControl(ch) || ch is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
            {
                buffer[len++] = ' ';
                continue;
            }

            buffer[len++] = ch;
        }

        var cleaned = new string(buffer[..len]).Trim().Trim('.');
        while (cleaned.Contains("..", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("..", string.Empty, StringComparison.Ordinal).Trim().Trim('.');
        }

        return cleaned.Length == 0 ? fallback : cleaned;
    }

    public static bool IsEbookExtension(string filePath) =>
        AllowedEbookExtensions.Contains(Path.GetExtension(filePath));

    public static bool IsEmbeddedReaderExtension(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        return string.Equals(ext, ".epub", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".kepub", StringComparison.OrdinalIgnoreCase);
    }

    public static bool HasValidEpubMagicBytes(ReadOnlySpan<byte> header) =>
        header.Length >= 4
        && header[0] == 0x50
        && header[1] == 0x4B
        && header[2] == 0x03
        && header[3] == 0x04;

    public static bool HasValidKindleMagicBytes(ReadOnlySpan<byte> header, string filePath)
    {
        var ext = Path.GetExtension(filePath);
        if (string.Equals(ext, ".epub", StringComparison.OrdinalIgnoreCase))
        {
            return HasValidEpubMagicBytes(header);
        }

        if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return header.Length >= 5
                && header[0] == 0x25
                && header[1] == 0x50
                && header[2] == 0x44
                && header[3] == 0x46
                && header[4] == 0x2D;
        }

        return false;
    }

    public static string GetContentType(string filePath) =>
        Path.GetExtension(filePath).ToUpperInvariant() switch
        {
            ".EPUB" or ".KEPUB" => "application/epub+zip",
            ".PDF" => "application/pdf",
            ".MOBI" => "application/x-mobipocket-ebook",
            ".AZW3" => "application/vnd.amazon.ebook",
            ".CBZ" => "application/vnd.comicbook+zip",
            ".CBR" => "application/vnd.comicbook-rar",
            _ => "application/octet-stream",
        };

    public static string GetFormatLabel(string filePath) =>
        Path.GetExtension(filePath).ToUpperInvariant() switch
        {
            ".EPUB" => "EPUB",
            ".KEPUB" => "KEPUB",
            ".PDF" => "PDF",
            ".AZW3" => "AZW3",
            ".MOBI" => "MOBI",
            ".CBZ" => "CBZ",
            ".CBR" => "CBR",
            _ => "eBook",
        };

    public static string BuildDownloadFileName(string title, string? primaryAuthor, string filePath)
    {
        var ext = Path.GetExtension(filePath);
        if (string.IsNullOrEmpty(ext))
        {
            return Path.GetFileName(filePath);
        }

        var safeTitle = SanitizeSegment(title, string.Empty);
        if (string.IsNullOrEmpty(safeTitle))
        {
            return Path.GetFileName(filePath);
        }

        var safeAuthor = SanitizeSegment(primaryAuthor ?? string.Empty, string.Empty);
        var normalizedExt = NormalizeEbookExtension(ext) ?? ext;
        return string.IsNullOrEmpty(safeAuthor)
            ? $"{safeTitle}{normalizedExt}"
            : $"{safeTitle} - {safeAuthor}{normalizedExt}";
    }
}
