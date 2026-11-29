using ErrorOr;
using Inkarr.Domain.Scoring;

namespace Inkarr.Infrastructure.Indexers;

public interface IIndexerService
{
    Task<ErrorOr<IReadOnlyList<ScoredRelease>>> SearchAsync(
        IndexerRuntimeConfig config,
        string query,
        ReleaseTarget target,
        CancellationToken cancellationToken);

    Task<ErrorOr<IndexerTestResult>> TestProwlarrAsync(
        string serverAddress,
        string apiKey,
        CancellationToken cancellationToken);

    Task<ErrorOr<IndexerTestResult>> TestNewznabAsync(
        string serverAddress,
        string apiKey,
        string categories,
        CancellationToken cancellationToken);
}
