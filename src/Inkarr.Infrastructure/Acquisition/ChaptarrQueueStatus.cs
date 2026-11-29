namespace Inkarr.Infrastructure.Acquisition;

public sealed record ChaptarrQueueStatus(
    string State,
    double Progress,
    string? Eta,
    string? Message,
    string? ImportedPath);
