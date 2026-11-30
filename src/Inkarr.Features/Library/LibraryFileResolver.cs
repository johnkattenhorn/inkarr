using Inkarr.Domain.Files;
using Inkarr.Domain.Requests;
using Inkarr.Infrastructure.Library;

namespace Inkarr.Features.Library;

internal static class LibraryFileResolver
{
    public static ResolvedLibraryFile? Resolve(
        string libraryDirectory,
        ILibraryService library,
        string title,
        IReadOnlyList<string> authors,
        string? isbn13,
        BookRequest? request,
        LibraryItem? ownedItem,
        ref IReadOnlyList<LibraryItem>? localItemsCache)
    {
        var primaryAuthor = authors.Count > 0 ? authors[0] : null;

        var fromRequest = TryResolveCandidate(libraryDirectory, request?.ImportedFilePath, title, primaryAuthor);
        if (fromRequest is not null)
        {
            return fromRequest;
        }

        var fromOwned = TryResolveCandidate(libraryDirectory, ownedItem?.FilePath, title, primaryAuthor ?? ownedItem?.Author);
        if (fromOwned is not null)
        {
            return fromOwned;
        }

        // Remote library adapters (Kavita/ABS/BookLore/Komga/CWA) may report container-local paths
        // outside Inkarr's mounted LibraryDirectory; fall back to matching inside LibraryDirectory.
        localItemsCache ??= LocalFolderLibraryScanner.Scan(libraryDirectory);
        var localMatch = library.FindMatch(localItemsCache, title, authors, isbn13);
        return TryResolveCandidate(libraryDirectory, localMatch?.FilePath, title, primaryAuthor ?? localMatch?.Author);
    }

    public static ResolvedLibraryFile? TryResolveCandidate(
        string libraryDirectory,
        string? candidatePath,
        string title,
        string? primaryAuthor)
    {
        if (string.IsNullOrWhiteSpace(candidatePath))
        {
            return null;
        }

        var safe = SafeFilePath.ResolveWithinRoot(libraryDirectory, candidatePath);
        if (safe.IsError || !File.Exists(safe.Value))
        {
            return null;
        }

        return new ResolvedLibraryFile(
            safe.Value,
            SafeFilePath.BuildDownloadFileName(title, primaryAuthor, safe.Value),
            SafeFilePath.GetContentType(safe.Value),
            SafeFilePath.GetFormatLabel(safe.Value));
    }
}
