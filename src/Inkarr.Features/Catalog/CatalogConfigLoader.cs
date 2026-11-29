using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Infrastructure.Catalog;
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
        IReadOnlyList<CatalogBook> books,
        CancellationToken cancellationToken)
    {
        if (books.Count == 0)
        {
            return [];
        }

        var refs = books.Select(static b => b.Ref).Distinct().ToArray();
        var activeRequests = await db.Requests
            .AsNoTracking()
            .Where(r => refs.Contains(r.BookRef) && r.Status != RequestStatus.Declined)
            .Select(static r => new { r.BookRef, r.Id, r.Status, r.Progress })
            .ToListAsync(cancellationToken);

        var lookup = activeRequests
            .GroupBy(static r => r.BookRef)
            .ToDictionary(
                static g => g.Key,
                static g =>
                {
                    var r = g.First();
                    return new BookStatusBadge(r.Status.ToString(), r.Id, r.Progress);
                });

        return [.. books.Select(b => CatalogBookDto.From(b, lookup.GetValueOrDefault(b.Ref)))];
    }
}
