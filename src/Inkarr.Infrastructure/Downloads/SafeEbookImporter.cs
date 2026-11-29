using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Files;

namespace Inkarr.Infrastructure.Downloads;

public static class SafeEbookImporter
{
    public static ErrorOr<string> Import(
        string completedPath,
        string libraryDirectory,
        string author,
        string title,
        EbookFormat preferredFormat)
    {
        if (string.IsNullOrWhiteSpace(completedPath))
        {
            return Error.Validation("import.missing_path", "Completed download path is missing.");
        }

        var sourceFile = SelectSourceEbook(completedPath, preferredFormat);
        if (sourceFile.IsError)
        {
            return sourceFile.Errors;
        }

        var ext = Path.GetExtension(sourceFile.Value);
        var targetResult = SafeFilePath.BuildImportTarget(libraryDirectory, author, title, ext);
        if (targetResult.IsError)
        {
            return targetResult.Errors;
        }

        var targetPath = targetResult.Value;
        var targetDir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(targetDir))
        {
            Directory.CreateDirectory(targetDir);
        }

        if (!string.Equals(Path.GetFullPath(sourceFile.Value), Path.GetFullPath(targetPath), StringComparison.Ordinal))
        {
            File.Copy(sourceFile.Value, targetPath, overwrite: true);
        }

        return targetPath;
    }

    private static ErrorOr<string> SelectSourceEbook(string completedPath, EbookFormat preferred)
    {
        if (File.Exists(completedPath))
        {
            return SafeFilePath.IsEbookExtension(completedPath)
                ? completedPath
                : Error.Forbidden("import.unsupported_file", "Downloaded file is not a supported eBook format.");
        }

        if (!Directory.Exists(completedPath))
        {
            return Error.NotFound("import.source_missing", "Completed download path was not found on disk.");
        }

        var files = Directory.EnumerateFiles(completedPath, "*.*", SearchOption.AllDirectories)
            .Where(static f => SafeFilePath.IsEbookExtension(f))
            .OrderByDescending(f => FormatRank(Path.GetExtension(f), preferred))
            .ThenByDescending(static f => new FileInfo(f).Length)
            .ToArray();

        return files.Length > 0
            ? files[0]
            : Error.NotFound("import.no_ebook_in_folder", "No supported eBook file was found in the downloaded folder.");
    }

    private static int FormatRank(string extension, EbookFormat preferred)
    {
        var ext = extension.ToUpperInvariant();
        if (preferred switch
        {
            EbookFormat.Epub => string.Equals(ext, ".EPUB", StringComparison.Ordinal),
            EbookFormat.Kepub => string.Equals(ext, ".KEPUB", StringComparison.Ordinal),
            EbookFormat.Azw3 => string.Equals(ext, ".AZW3", StringComparison.Ordinal),
            EbookFormat.Mobi => string.Equals(ext, ".MOBI", StringComparison.Ordinal),
            EbookFormat.Pdf => string.Equals(ext, ".PDF", StringComparison.Ordinal),
            _ => false,
        })
        {
            return 100;
        }

        return ext switch
        {
            ".EPUB" => 80,
            ".KEPUB" => 70,
            ".AZW3" => 60,
            ".MOBI" => 40,
            ".PDF" => 20,
            _ => 10,
        };
    }
}
