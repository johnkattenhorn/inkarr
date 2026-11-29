using ErrorOr;

namespace Inkarr.Infrastructure.Downloads;

public interface IDownloadClientRouter
{
    Task<ErrorOr<DownloadClientTestResult>> TestAsync(
        DownloadClientRuntimeConfig config,
        CancellationToken cancellationToken);

    Task<ErrorOr<DownloadSubmissionResult>> SubmitAsync(
        IReadOnlyList<DownloadClientRuntimeConfig> configs,
        string protocol,
        Uri downloadUri,
        string releaseTitle,
        CancellationToken cancellationToken);

    Task<ErrorOr<DownloadStatusResult>> GetStatusAsync(
        IReadOnlyList<DownloadClientRuntimeConfig> configs,
        string clientKind,
        string externalRef,
        CancellationToken cancellationToken);
}
