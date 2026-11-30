using System.IO.Compression;
using ErrorOr;
using Inkarr.Domain.Files;

namespace Inkarr.Infrastructure.Library;

public static class SafeLocalFile
{
    private const long MaxEmbeddedEpubBytes = 100L * 1024L * 1024L;
    private const long MaxEpubUncompressedBytes = 250L * 1024L * 1024L;
    private const int MaxEpubEntries = 5_000;

    public static ErrorOr<string> ResolveExistingWithinRoot(string rootDirectory, string candidatePath)
    {
        var safe = SafeFilePath.ResolveWithinRoot(rootDirectory, candidatePath);
        if (safe.IsError)
        {
            return safe.Errors;
        }

        var fullPath = safe.Value;
        if (!File.Exists(fullPath))
        {
            return Error.NotFound("file.missing", "The eBook file no longer exists on disk.");
        }

        var fullRoot = Path.GetFullPath(rootDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (HasSymlinkInsideRoot(fullRoot, fullPath))
        {
            return Error.Forbidden("file.symlink_forbidden", "Symbolic links are not permitted for library files.");
        }

        return fullPath;
    }

    public static ErrorOr<Success> VerifyEpubContent(string filePath)
    {
        if (!SafeFilePath.IsEmbeddedReaderExtension(filePath))
        {
            return Error.Validation(
                "reader.unsupported_format",
                "The built-in Inkarr reader supports EPUB files only.");
        }

        try
        {
            var fileInfo = new FileInfo(filePath);
            if (fileInfo.Length > MaxEmbeddedEpubBytes)
            {
                return Error.Validation(
                    "reader.file_too_large",
                    "This EPUB exceeds the 100 MB embedded reader limit. Use Download or OPDS instead.");
            }

            using var stream = File.OpenRead(filePath);
            Span<byte> header = stackalloc byte[4];
            var read = stream.Read(header);
            if (!SafeFilePath.HasValidEpubMagicBytes(header[..read]))
            {
                return Error.Validation("reader.invalid_epub", "The file content does not match a valid EPUB archive.");
            }

            stream.Position = 0;
            return ValidateEpubArchiveStructure(stream);
        }
        catch (InvalidDataException)
        {
            return Error.Validation("reader.invalid_epub", "The EPUB archive is corrupted or invalid.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error.NotFound("file.unreadable", "Unable to read the eBook file from disk.");
        }
    }

    public static ErrorOr<Success> VerifyKindleContent(string filePath)
    {
        try
        {
            Span<byte> header = stackalloc byte[8];
            using var stream = File.OpenRead(filePath);
            var read = stream.Read(header);
            if (!SafeFilePath.HasValidKindleMagicBytes(header[..read], filePath))
            {
                return Error.Validation(
                    "kindle.invalid_file_content",
                    "The file content does not match a valid EPUB or PDF document.");
            }

            return Result.Success;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error.NotFound("file.unreadable", "Unable to read the eBook file from disk.");
        }
    }

    private static ErrorOr<Success> ValidateEpubArchiveStructure(FileStream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > MaxEpubEntries)
        {
            return Error.Validation("reader.invalid_epub", "The EPUB archive exceeds the allowed entry limit.");
        }

        var hasContainer = false;
        long totalUncompressed = 0;
        foreach (var entry in zip.Entries)
        {
            if (string.Equals(entry.FullName, "META-INF/container.xml", StringComparison.OrdinalIgnoreCase))
            {
                hasContainer = true;
            }

            totalUncompressed += entry.Length;
            if (totalUncompressed > MaxEpubUncompressedBytes)
            {
                return Error.Validation("reader.file_too_large", "The EPUB archive exceeds the safe uncompressed size limit.");
            }
        }

        return hasContainer
            ? Result.Success
            : Error.Validation("reader.invalid_epub", "The archive is missing META-INF/container.xml and is not a valid EPUB.");
    }

    private static bool HasSymlinkInsideRoot(string fullRoot, string fullPath)
    {
        var fileInfo = new FileInfo(fullPath);
        if (fileInfo.LinkTarget is not null)
        {
            return true;
        }

        var prefix = fullRoot + Path.DirectorySeparatorChar;
        var dir = fileInfo.Directory;
        while (dir is not null && dir.FullName.StartsWith(prefix, StringComparison.Ordinal))
        {
            if (dir.LinkTarget is not null)
            {
                return true;
            }

            dir = dir.Parent;
        }

        return false;
    }
}
