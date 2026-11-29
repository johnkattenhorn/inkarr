using Inkarr.Domain.Settings;

namespace Inkarr.Infrastructure.Indexers;

public sealed record IndexerRuntimeConfig(
    IndexerSettings Settings,
    string ProwlarrApiKey,
    string NewznabApiKey);
