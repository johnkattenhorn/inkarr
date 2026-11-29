using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateIndexerSettings
{
    public sealed record Request(
        bool ProwlarrEnabled,
        string ProwlarrAddress,
        string? ProwlarrApiKey,
        bool ClearProwlarrApiKey,
        string ProwlarrCategories,
        bool NewznabEnabled,
        string NewznabAddress,
        string? NewznabApiKey,
        bool ClearNewznabApiKey,
        string NewznabCategories,
        bool AutoPickEnabled,
        bool RequireAuthor,
        int MinAutoScore);

    public sealed record Response(GetIndexerSettings.Response Settings);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var settings = await db.IndexerSettings
                .AsTracking()
                .FirstOrDefaultAsync(static i => i.Id == IndexerSettings.SingletonId, cancellationToken);

            if (settings is null)
            {
                settings = IndexerSettings.CreateDefault(now);
                db.IndexerSettings.Add(settings);
            }

            var prowlarrProtected = request.ClearProwlarrApiKey
                ? string.Empty
                : !string.IsNullOrWhiteSpace(request.ProwlarrApiKey)
                    ? secrets.Protect(request.ProwlarrApiKey.Trim())
                    : null;

            var newznabProtected = request.ClearNewznabApiKey
                ? string.Empty
                : !string.IsNullOrWhiteSpace(request.NewznabApiKey)
                    ? secrets.Protect(request.NewznabApiKey.Trim())
                    : null;

            var updated = settings.Update(
                request.ProwlarrEnabled,
                request.ProwlarrAddress,
                prowlarrProtected,
                request.ProwlarrCategories,
                request.NewznabEnabled,
                request.NewznabAddress,
                newznabProtected,
                request.NewznabCategories,
                request.AutoPickEnabled,
                request.RequireAuthor,
                request.MinAutoScore,
                now);

            if (updated.IsError)
            {
                return updated.Errors;
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(GetIndexerSettings.Handler.From(settings));
        }
    }
}
