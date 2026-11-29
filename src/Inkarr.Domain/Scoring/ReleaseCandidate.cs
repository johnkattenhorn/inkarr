namespace Inkarr.Domain.Scoring;

public sealed record ReleaseCandidate(
    string Title,
    long SizeBytes,
    string Protocol,
    int? Seeders);
