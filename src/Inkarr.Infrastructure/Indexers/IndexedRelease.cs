namespace Inkarr.Infrastructure.Indexers;

public sealed record IndexedRelease(
    string ReleaseKey,
    string Title,
    string Indexer,
    string Protocol,
    Uri DownloadUri,
    Uri? InfoUri,
    long SizeBytes,
    int? Seeders,
    DateTimeOffset? PublishDate);
