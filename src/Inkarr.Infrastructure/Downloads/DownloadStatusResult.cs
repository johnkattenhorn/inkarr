namespace Inkarr.Infrastructure.Downloads;

public sealed record DownloadStatusResult(
    string State,
    double Progress,
    string? Eta,
    string? MessageCode,
    string? CompletedPath);
