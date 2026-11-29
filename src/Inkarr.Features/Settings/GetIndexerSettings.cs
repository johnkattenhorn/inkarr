using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetIndexerSettings
{
    public sealed record Request;

    public sealed record Response(
        bool ProwlarrEnabled,
        string ProwlarrAddress,
        bool HasProwlarrApiKey,
        string ProwlarrCategories,
        bool NewznabEnabled,
        string NewznabAddress,
        bool HasNewznabApiKey,
        string NewznabCategories,
        bool AutoPickEnabled,
        bool RequireAuthor,
        int MinAutoScore);

    public sealed class Handler(InkarrDbContext db, TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var settings = await db.IndexerSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static i => i.Id == IndexerSettings.SingletonId, cancellationToken)
                ?? IndexerSettings.CreateDefault(clock.GetUtcNow());

            return From(settings);
        }

        internal static Response From(IndexerSettings s) =>
            new(
                s.ProwlarrEnabled,
                s.ProwlarrAddress,
                !string.IsNullOrEmpty(s.ProwlarrApiKeyProtected),
                s.ProwlarrCategories,
                s.NewznabEnabled,
                s.NewznabAddress,
                !string.IsNullOrEmpty(s.NewznabApiKeyProtected),
                s.NewznabCategories,
                s.AutoPickEnabled,
                s.RequireAuthor,
                s.MinAutoScore);
    }
}
