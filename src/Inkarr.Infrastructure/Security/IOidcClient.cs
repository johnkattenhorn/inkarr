using ErrorOr;

namespace Inkarr.Infrastructure.Security;

public interface IOidcClient
{
    Task<ErrorOr<string>> TestDiscoveryAsync(string issuer, CancellationToken cancellationToken);
    Task<ErrorOr<Uri>> StartAsync(OidcConfigInput config, Uri callbackUrl, CancellationToken cancellationToken);
    Task<ErrorOr<OidcIdentity>> CompleteAsync(OidcConfigInput config, string state, string code, CancellationToken cancellationToken);
}
