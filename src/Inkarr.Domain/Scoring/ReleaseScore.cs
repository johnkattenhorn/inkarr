namespace Inkarr.Domain.Scoring;

public sealed record ReleaseScore(
    int Score,
    bool AutoPickAllowed,
    IReadOnlyList<string> PositiveSignals,
    IReadOnlyList<string> NegativeSignals);
