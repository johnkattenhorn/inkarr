using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class TestIndexerConnection
{
    public sealed record Request(
        string Provider,
        string ServerAddress,
        string? ApiKey,
        string Categories);

    public sealed record Response(IndexerTestResult Result);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IIndexerService indexers) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var stored = await db.IndexerSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static i => i.Id == IndexerSettings.SingletonId, cancellationToken);

            var isProwlarr = string.Equals(request.Provider.Trim(), "prowlarr", StringComparison.OrdinalIgnoreCase);
            var isNewznab = string.Equals(request.Provider.Trim(), "newznab", StringComparison.OrdinalIgnoreCase);
            if (!isProwlarr && !isNewznab)
            {
                return Error.Validation("indexer.invalid_provider", "Provider must be Prowlarr or Newznab.");
            }

            var storedKey = isProwlarr ? stored?.ProwlarrApiKeyProtected : stored?.NewznabApiKeyProtected;
            var key = !string.IsNullOrWhiteSpace(request.ApiKey)
                ? request.ApiKey.Trim()
                : !string.IsNullOrEmpty(storedKey)
                    ? secrets.Unprotect(storedKey)
                    : string.Empty;

            var result = isProwlarr
                ? await indexers.TestProwlarrAsync(request.ServerAddress, key, cancellationToken)
                : await indexers.TestNewznabAsync(request.ServerAddress, key, request.Categories, cancellationToken);

            return result.IsError ? result.Errors : new Response(result.Value);
        }
    }
}
