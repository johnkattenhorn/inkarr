using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Scoring;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class SearchRequestReleases
{
    public sealed record Request(RequestId Id, string? QueryOverride);

    public sealed record Response(
        string Query,
        bool HasUsenetClient,
        bool HasTorrentClient,
        IReadOnlyList<ScoredRelease> Releases);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IIndexerService indexers,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var entity = await db.Requests
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
            if (entity is null)
            {
                return Error.NotFound("request.not_found", "Request not found.");
            }

            var idxCfg = await RequestConfigLoader.LoadIndexersAsync(db, secrets, clock, cancellationToken);
            if (!idxCfg.Settings.ProwlarrEnabled && !idxCfg.Settings.NewznabEnabled)
            {
                return Error.Validation("indexers.none_enabled", "Enable Prowlarr or Newznab in Settings first.");
            }

            var clients = await RequestConfigLoader.LoadDownloadClientsAsync(db, secrets, clock, cancellationToken);
            var hasUsenet = clients.Any(static c => c.Settings.Enabled && string.Equals(c.Settings.Protocol, "usenet", StringComparison.OrdinalIgnoreCase));
            var hasTorrent = clients.Any(static c => c.Settings.Enabled && string.Equals(c.Settings.Protocol, "torrent", StringComparison.OrdinalIgnoreCase));

            var query = !string.IsNullOrWhiteSpace(request.QueryOverride)
                ? request.QueryOverride.Trim()
                : string.IsNullOrWhiteSpace(entity.PrimaryAuthor)
                    ? entity.Title
                    : $"{entity.Title} {entity.PrimaryAuthor}";

            var target = new ReleaseTarget(entity.Title, [entity.PrimaryAuthor], "english", entity.PreferredFormat, idxCfg.Settings.RequireAuthor);
            var results = await indexers.SearchAsync(idxCfg, query, target, cancellationToken);
            if (results.IsError)
            {
                return results.Errors;
            }

            return new Response(query, hasUsenet, hasTorrent, results.Value);
        }
    }
}
