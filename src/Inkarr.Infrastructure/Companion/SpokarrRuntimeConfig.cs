namespace Inkarr.Infrastructure.Companion;

public sealed record SpokarrRuntimeConfig(
    string ServerAddress,
    string PublicAddress,
    string Username,
    string Password);
