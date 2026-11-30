namespace Inkarr.Infrastructure.Companion;

public sealed record SpokarrRequestResult(
    string RequestId,
    string Asin,
    string Status);
