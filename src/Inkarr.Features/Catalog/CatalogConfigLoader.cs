using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Features.Library;
using Inkarr.Features.Requests;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Catalog;

internal static class CatalogConfigLoader
{
    public static async Task<CatalogRuntimeConfig> LoadAsync(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var settings = await db.CatalogSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(static c => c.Id == CatalogSettings.SingletonId, cancellationToken)
            ?? CatalogSettings.CreateDefault(clock.GetUtcNow());

        var hcToken = string.IsNullOrEmpty(settings.HardcoverTokenProtected)
            ? string.Empty
            : secrets.Unprotect(settings.HardcoverTokenProtected);
        var gbKey = string.IsNullOrEmpty(settings.GoogleBooksApiKeyProtected)
            ? string.Empty
            : secrets.Unprotect(settings.GoogleBooksApiKeyProtected);

        return new CatalogRuntimeConfig(hcToken, gbKey, settings);
    }

    public static async Task<IReadOnlyList<CatalogBookDto>> AnnotateAsync(
        InkarrDbContext db,
        ISecretProtector secrets,
        ILibraryService library,
        LibraryPathOptions libraryPath,
        TimeProvider clock,
        IReadOnlyList<CatalogBook> books,
        CancellationToken cancellationToken)
    {
        if (books.Count == 0)
        {
            return [];
        }

        var libCfg = await RequestConfigLoader.LoadLibraryAsync(db, secrets, libraryPath, clock, cancellationToken);
        var libItems = await library.GetItemsAsync(libCfg, cancellationToken);

        var refs = books.Select(static b => b.Ref).Distinct().ToArray();
        var activeRequests = await db.Requests
            .AsNoTracking()
            .Where(r => refs.Contains(r.BookRef) && r.Status != RequestStatus.Declined)
            .ToListAsync(cancellationToken);

        var reqLookup = activeRequests
            .GroupBy(static r => r.BookRef)
            .ToDictionary(static g => g.Key, static g => g.First());

        var localItemsCache = string.Equals(libCfg.Settings.Provider, "LocalFolder", StringComparison.OrdinalIgnoreCase)
            ? libItems
            : (IReadOnlyList<LibraryItem>?)null;
        var fallbackLink = BuildFallbackLibraryLink(libCfg.Settings);

        var output = new List<CatalogBookDto>(books.Count);
        foreach (var book in books)
        {
            reqLookup.TryGetValue(book.Ref, out var req);
            var owned = library.FindMatch(libItems, book.Title, book.Authors, book.Isbn13);
            ResolvedLibraryFile? resolved = null;
            if (owned is not null || req?.Status == RequestStatus.Available || !string.IsNullOrEmpty(req?.ImportedFilePath))
            {
                resolved = LibraryFileResolver.Resolve(
                    libraryPath.LibraryDirectory,
                    library,
                    book.Title,
                    book.Authors,
                    book.Isbn13,
                    req,
                    owned,
                    ref localItemsCache);
            }

            var badge = ResolveBadge(owned, req, libCfg.Settings.Provider, fallbackLink, resolved);
            output.Add(CatalogBookDto.From(book, badge));
        }

        return output;
    }

    private static string? BuildFallbackLibraryLink(LibrarySettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.PublicAddress))
        {
            return null;
        }

        var baseUrl = settings.PublicAddress.TrimEnd('/');
        if (string.Equals(settings.Provider, "Audiobookshelf", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(settings.LibraryId))
        {
            return $"{baseUrl}/library/{Uri.EscapeDataString(settings.LibraryId)}";
        }

        if (string.Equals(settings.Provider, "Kavita", StringComparison.OrdinalIgnoreCase))
        {
            return !string.IsNullOrWhiteSpace(settings.LibraryId)
                ? $"{baseUrl}/library/{Uri.EscapeDataString(settings.LibraryId)}"
                : baseUrl;
        }

        if (string.Equals(settings.Provider, "Komga", StringComparison.OrdinalIgnoreCase))
        {
            return !string.IsNullOrWhiteSpace(settings.LibraryId)
                ? $"{baseUrl}/libraries/{Uri.EscapeDataString(settings.LibraryId)}"
                : baseUrl;
        }

        return string.Equals(settings.Provider, "BookLore", StringComparison.OrdinalIgnoreCase)
            || string.Equals(settings.Provider, "CalibreWeb", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : null;
    }

    private static BookStatusBadge? ResolveBadge(
        LibraryItem? owned,
        BookRequest? req,
        string provider,
        string? fallbackLink,
        ResolvedLibraryFile? resolved)
    {
        var canDownload = resolved is not null;
        var format = resolved?.FormatLabel;

        if (owned is not null)
        {
            return new BookStatusBadge(
                "Available",
                req?.Id,
                Progress: 100,
                owned.ReadLink ?? req?.LibraryLink ?? fallbackLink,
                canDownload,
                provider,
                format);
        }

        if (req is not null)
        {
            var readLink = req.LibraryLink ?? (req.Status == RequestStatus.Available ? fallbackLink : null);
            return new BookStatusBadge(
                req.Status.ToString(),
                req.Id,
                req.Progress,
                readLink,
                canDownload,
                provider,
                format);
        }

        return null;
    }
}
