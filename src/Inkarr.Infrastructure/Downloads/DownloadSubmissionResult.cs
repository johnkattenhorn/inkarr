namespace Inkarr.Infrastructure.Downloads;

public sealed record DownloadSubmissionResult(
    string ClientKind,
    string ExternalRef);
