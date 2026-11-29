namespace Inkarr.Infrastructure.Security;

public sealed record OidcIdentity(
    string Subject,
    string? Username,
    string? Email,
    bool EmailVerified);
