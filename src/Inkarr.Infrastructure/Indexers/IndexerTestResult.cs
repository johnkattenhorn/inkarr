namespace Inkarr.Infrastructure.Indexers;

public sealed record IndexerTestResult(
    string Provider,
    string Summary,
    int SampleCount);
