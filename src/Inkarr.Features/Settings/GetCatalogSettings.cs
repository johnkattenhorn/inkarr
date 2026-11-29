using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetCatalogSettings
{
    public sealed record Request;

    public sealed record Response(
        bool HasHardcoverToken,
        bool HasGoogleBooksApiKey,
        string ContentLanguage,
        IReadOnlyList<string> DiscoverGenres,
        IReadOnlyList<string> HiddenGenres,
        int RowItems);

    public sealed class Handler(InkarrDbContext db, TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var settings = await db.CatalogSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static c => c.Id == CatalogSettings.SingletonId, cancellationToken)
                ?? CatalogSettings.CreateDefault(clock.GetUtcNow());

            return new Response(
                HasHardcoverToken: !string.IsNullOrEmpty(settings.HardcoverTokenProtected),
                HasGoogleBooksApiKey: !string.IsNullOrEmpty(settings.GoogleBooksApiKeyProtected),
                settings.ContentLanguage,
                settings.GetDiscoverGenres(),
                settings.GetHiddenGenres(),
                settings.RowItems);
        }
    }
}
