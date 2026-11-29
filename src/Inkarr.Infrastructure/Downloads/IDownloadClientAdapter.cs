using ErrorOr;

namespace Inkarr.Infrastructure.Downloads;

public interface IDownloadClientAdapter
{
    string ClientKind { get; }
    string Protocol { get; }

    Task<ErrorOr<DownloadClientTestResult>> TestAsync(
        DownloadClientRuntimeConfig config,
        CancellationToken cancellationToken);

    Task<ErrorOr<DownloadSubmissionResult>> SubmitAsync(
        DownloadClientRuntimeConfig config,
        Uri downloadUri,
        string releaseTitle,
        CancellationToken cancellationToken);

    Task<ErrorOr<DownloadStatusResult>> GetStatusAsync(
        DownloadClientRuntimeConfig config,
        string externalRef,
        CancellationToken cancellationToken);
}
