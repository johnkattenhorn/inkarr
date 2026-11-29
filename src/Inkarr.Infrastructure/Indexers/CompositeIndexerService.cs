using ErrorOr;
using Inkarr.Domain.Scoring;

namespace Inkarr.Infrastructure.Indexers;

public sealed class CompositeIndexerService(
    ProwlarrIndexerClient prowlarr,
    NewznabIndexerClient newznab) : IIndexerService
{
    public async Task<ErrorOr<IReadOnlyList<ScoredRelease>>> SearchAsync(
        IndexerRuntimeConfig config,
        string query,
        ReleaseTarget target,
        CancellationToken cancellationToken)
    {
        var raw = new List<IndexedRelease>();
        var errors = new List<Error>();

        if (config.Settings.ProwlarrEnabled && !string.IsNullOrEmpty(config.Settings.ProwlarrAddress))
        {
            var res = await prowlarr.SearchAsync(
                config.Settings.ProwlarrAddress,
                config.ProwlarrApiKey,
                config.Settings.ProwlarrCategories,
                query,
                cancellationToken);
            if (res.IsError)
            {
                errors.AddRange(res.Errors);
            }
            else
            {
                raw.AddRange(res.Value);
            }
        }

        if (config.Settings.NewznabEnabled && !string.IsNullOrEmpty(config.Settings.NewznabAddress))
        {
            var res = await newznab.SearchAsync(
                config.Settings.NewznabAddress,
                config.NewznabApiKey,
                config.Settings.NewznabCategories,
                query,
                cancellationToken);
            if (res.IsError)
            {
                errors.AddRange(res.Errors);
            }
            else
            {
                raw.AddRange(res.Value);
            }
        }

        if (raw.Count == 0 && errors.Count > 0)
        {
            return errors;
        }

        return ScoreAndSort(raw, config, target);
    }

    private static List<ScoredRelease> ScoreAndSort(
        List<IndexedRelease> raw,
        IndexerRuntimeConfig config,
        ReleaseTarget target)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scored = new List<ScoredRelease>(raw.Count);
        var effectiveTarget = target with { RequireAuthor = target.RequireAuthor || config.Settings.RequireAuthor };

        foreach (var item in raw)
        {
            if (!seen.Add(item.DownloadUri.AbsoluteUri))
            {
                continue;
            }

            var s = ReleaseScorer.Score(
                effectiveTarget,
                new ReleaseCandidate(item.Title, item.SizeBytes, item.Protocol, item.Seeders));
            scored.Add(new ScoredRelease(
                item.ReleaseKey,
                item.Title,
                item.Indexer,
                item.Protocol,
                item.DownloadUri,
                item.InfoUri,
                item.SizeBytes,
                item.Seeders,
                item.PublishDate,
                s.Score,
                s.AutoPickAllowed && s.Score >= config.Settings.MinAutoScore,
                s.PositiveSignals,
                s.NegativeSignals));
        }

        scored.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        return scored;
    }

    public Task<ErrorOr<IndexerTestResult>> TestProwlarrAsync(
        string serverAddress,
        string apiKey,
        CancellationToken cancellationToken) =>
        prowlarr.TestAsync(serverAddress, apiKey, cancellationToken);

    public Task<ErrorOr<IndexerTestResult>> TestNewznabAsync(
        string serverAddress,
        string apiKey,
        string categories,
        CancellationToken cancellationToken) =>
        newznab.TestAsync(serverAddress, apiKey, categories, cancellationToken);
}
