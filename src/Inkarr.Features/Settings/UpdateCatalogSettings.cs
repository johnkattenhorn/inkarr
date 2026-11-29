using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateCatalogSettings
{
    public sealed record Request(
        string? HardcoverToken,
        bool ClearHardcoverToken,
        string? GoogleBooksApiKey,
        bool ClearGoogleBooksApiKey,
        string ContentLanguage,
        IReadOnlyList<string> DiscoverGenres,
        IReadOnlyList<string> HiddenGenres,
        int RowItems);

    public sealed record Response(GetCatalogSettings.Response Settings);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var settings = await db.CatalogSettings
                .AsTracking()
                .FirstOrDefaultAsync(static c => c.Id == CatalogSettings.SingletonId, cancellationToken);

            var isNew = settings is null;
            settings ??= CatalogSettings.CreateDefault(now);

            var hcProtected = ResolveSecret(request.HardcoverToken, request.ClearHardcoverToken, secrets);
            var gbProtected = ResolveSecret(request.GoogleBooksApiKey, request.ClearGoogleBooksApiKey, secrets);

            var updated = settings.Update(
                hcProtected,
                gbProtected,
                request.ContentLanguage,
                request.DiscoverGenres,
                request.HiddenGenres,
                request.RowItems,
                now);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            if (isNew)
            {
                db.CatalogSettings.Add(settings);
            }

            await db.SaveChangesAsync(cancellationToken);
            catalog.InvalidateCache();

            return new Response(new GetCatalogSettings.Response(
                HasHardcoverToken: !string.IsNullOrEmpty(settings.HardcoverTokenProtected),
                HasGoogleBooksApiKey: !string.IsNullOrEmpty(settings.GoogleBooksApiKeyProtected),
                settings.ContentLanguage,
                settings.GetDiscoverGenres(),
                settings.GetHiddenGenres(),
                settings.RowItems));
        }

        private static string? ResolveSecret(string? incoming, bool clear, ISecretProtector secrets)
        {
            if (clear)
            {
                return string.Empty;
            }

            return !string.IsNullOrWhiteSpace(incoming) ? secrets.Protect(incoming.Trim()) : null;
        }
    }
}
