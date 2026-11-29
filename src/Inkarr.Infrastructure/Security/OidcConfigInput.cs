namespace Inkarr.Infrastructure.Security;

public sealed record OidcConfigInput(
    string Issuer,
    string ClientId,
    string ClientSecret,
    string UsernameClaim);
