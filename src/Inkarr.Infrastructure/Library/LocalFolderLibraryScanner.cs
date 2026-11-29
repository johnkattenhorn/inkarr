using Inkarr.Domain.Files;

namespace Inkarr.Infrastructure.Library;

public sealed class LocalFolderLibraryScanner
{
    public static IReadOnlyList<LibraryItem> Scan(string libraryDirectory)
    {
        if (string.IsNullOrWhiteSpace(libraryDirectory) || !Directory.Exists(libraryDirectory))
        {
            return [];
        }

        var root = Path.GetFullPath(libraryDirectory);
        var items = new List<LibraryItem>();
        foreach (var file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
        {
            if (!SafeFilePath.IsEbookExtension(file))
            {
                continue;
            }

            var relative = Path.GetRelativePath(root, file);
            var segments = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
            var fileName = Path.GetFileNameWithoutExtension(file);
            var (author, title) = ExtractAuthorAndTitle(segments, fileName);
            items.Add(new LibraryItem(relative, title, author, Isbn13: null, FilePath: file, ReadLink: null));
        }

        return items;
    }

    private static (string Author, string Title) ExtractAuthorAndTitle(string[] segments, string fileName)
    {
        if (segments.Length >= 3)
        {
            // Layout: Author/Title/Book.epub
            return (segments[0], segments[1]);
        }

        if (segments.Length == 2)
        {
            // Layout: Author/Book.epub
            return (segments[0], fileName);
        }

        var parts = fileName.Split(" - ", 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 ? (parts[0], parts[1]) : (string.Empty, fileName);
    }
}
