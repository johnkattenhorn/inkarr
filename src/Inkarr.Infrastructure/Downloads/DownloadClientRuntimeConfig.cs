using Inkarr.Domain.Settings;

namespace Inkarr.Infrastructure.Downloads;

public sealed record DownloadClientRuntimeConfig(
    DownloadClientSettings Settings,
    string Secret);
