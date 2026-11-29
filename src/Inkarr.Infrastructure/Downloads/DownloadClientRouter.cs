using ErrorOr;

namespace Inkarr.Infrastructure.Downloads;

public sealed class DownloadClientRouter(IEnumerable<IDownloadClientAdapter> adapters) : IDownloadClientRouter
{
    private readonly Dictionary<string, IDownloadClientAdapter> _byKind =
        adapters.ToDictionary(static a => a.ClientKind, StringComparer.OrdinalIgnoreCase);

    public Task<ErrorOr<DownloadClientTestResult>> TestAsync(
        DownloadClientRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        if (!_byKind.TryGetValue(config.Settings.ClientKind, out var adapter))
        {
            return Task.FromResult<ErrorOr<DownloadClientTestResult>>(
                Error.Validation("download_client.unknown", "Unsupported download client."));
        }

        return adapter.TestAsync(config, cancellationToken);
    }

    public async Task<ErrorOr<DownloadSubmissionResult>> SubmitAsync(
        IReadOnlyList<DownloadClientRuntimeConfig> configs,
        string protocol,
        Uri downloadUri,
        string releaseTitle,
        CancellationToken cancellationToken)
    {
        var eligible = configs
            .Where(c => c.Settings.Enabled && string.Equals(c.Settings.Protocol, protocol, StringComparison.OrdinalIgnoreCase))
            .OrderBy(static c => c.Settings.Priority)
            .ToArray();

        if (eligible.Length == 0)
        {
            return Error.Validation("download_client.none_for_protocol", $"No enabled download client is configured for {protocol}.");
        }

        List<Error>? lastErrors = null;
        foreach (var cfg in eligible)
        {
            if (!_byKind.TryGetValue(cfg.Settings.ClientKind, out var adapter))
            {
                continue;
            }

            var res = await adapter.SubmitAsync(cfg, downloadUri, releaseTitle, cancellationToken);
            if (!res.IsError)
            {
                return res.Value;
            }

            lastErrors = res.Errors;
        }

        return lastErrors ?? [Error.Failure("download_client.failed", "All matching download clients failed.")];
    }

    public Task<ErrorOr<DownloadStatusResult>> GetStatusAsync(
        IReadOnlyList<DownloadClientRuntimeConfig> configs,
        string clientKind,
        string externalRef,
        CancellationToken cancellationToken)
    {
        var cfg = configs.FirstOrDefault(c => string.Equals(c.Settings.ClientKind, clientKind, StringComparison.OrdinalIgnoreCase));
        if (cfg is null || !_byKind.TryGetValue(clientKind, out var adapter))
        {
            return Task.FromResult<ErrorOr<DownloadStatusResult>>(
                Error.NotFound("download_client.not_configured", "Download client is no longer configured."));
        }

        return adapter.GetStatusAsync(cfg, externalRef, cancellationToken);
    }
}
