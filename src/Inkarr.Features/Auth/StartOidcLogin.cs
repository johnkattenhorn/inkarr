using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Auth;

public static class StartOidcLogin
{
    public sealed record Request(Uri CallbackUrl);

    public sealed record Response(Uri AuthorizationUrl);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IOidcClient oidc) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var hasOwner = await db.Users
                .AsNoTracking()
                .AnyAsync(static u => u.Role == UserRole.Owner, cancellationToken);
            if (!hasOwner)
            {
                return Error.Forbidden("oidc.setup_required", "Complete initial owner setup before using SSO.");
            }

            var settings = await db.OidcSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static o => o.Id == OidcSettings.SingletonId, cancellationToken);

            if (settings is null || !settings.Enabled)
            {
                return Error.Validation("oidc.disabled", "Single sign-on is not enabled.");
            }

            var secret = string.IsNullOrEmpty(settings.ClientSecretProtected)
                ? string.Empty
                : secrets.Unprotect(settings.ClientSecretProtected);
            var input = new OidcConfigInput(settings.Issuer, settings.ClientId, secret, settings.UsernameClaim);
            var url = await oidc.StartAsync(input, request.CallbackUrl, cancellationToken);
            if (url.IsError)
            {
                return url.Errors;
            }

            return new Response(url.Value);
        }
    }
}
