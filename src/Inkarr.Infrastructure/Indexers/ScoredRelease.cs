namespace Inkarr.Infrastructure.Indexers;

public sealed record ScoredRelease(
    string ReleaseKey,
    string Title,
    string Indexer,
    string Protocol,
    Uri DownloadUri,
    Uri? InfoUri,
    long SizeBytes,
    int? Seeders,
    DateTimeOffset? PublishDate,
    int Score,
    bool AutoPickAllowed,
    IReadOnlyList<string> PositiveSignals,
    IReadOnlyList<string> NegativeSignals);
