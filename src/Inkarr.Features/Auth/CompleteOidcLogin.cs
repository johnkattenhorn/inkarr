using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Auth;

public static class CompleteOidcLogin
{
    public sealed record Request(string State, string Code);

    public sealed record Response(UserSummary User, string SessionToken);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IOidcClient oidc,
        ITokenGenerator tokens,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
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
            var identityResult = await oidc.CompleteAsync(input, request.State, request.Code, cancellationToken);
            if (identityResult.IsError)
            {
                return identityResult.Errors;
            }

            var identity = identityResult.Value;
            var user = await MatchUserAsync(db, identity, cancellationToken);
            if (user is null)
            {
                return Error.Forbidden("oidc.no_account", "No Inkarr account matches your SSO identity. Ask an admin for an invite.");
            }

            if (user.IsDisabled)
            {
                return Error.Forbidden("auth.account_disabled", "This account has been disabled.");
            }

            var now = clock.GetUtcNow();
            if (string.IsNullOrEmpty(user.OidcSubject))
            {
                user.LinkOidcSubject(identity.Subject);
            }

            user.RecordLogin(now);
            var rawToken = tokens.GenerateHexToken(32);
            var session = UserSession.Create(user.Id, tokens.ComputeSha256Hex(rawToken), SetupOwner.SessionLifetime, now);
            db.Sessions.Add(session);
            await db.SaveChangesAsync(cancellationToken);

            return new Response(UserSummary.From(user), rawToken);
        }

        private static async Task<User?> MatchUserAsync(
            InkarrDbContext db,
            OidcIdentity identity,
            CancellationToken cancellationToken)
        {
            var bySub = await db.Users
                .AsTracking()
                .FirstOrDefaultAsync(u => u.OidcSubject == identity.Subject, cancellationToken);
            if (bySub is not null)
            {
                return bySub;
            }

            if (!string.IsNullOrWhiteSpace(identity.Username))
            {
                var uname = identity.Username.Trim().ToUpperInvariant();
                var byName = await db.Users
                    .AsTracking()
                    .FirstOrDefaultAsync(u => u.NormalizedUsername == uname, cancellationToken);
                if (byName is not null)
                {
                    return byName;
                }
            }

            if (identity.EmailVerified && !string.IsNullOrWhiteSpace(identity.Email))
            {
                var email = identity.Email.Trim().ToUpperInvariant();
                return await db.Users
                    .AsTracking()
                    .FirstOrDefaultAsync(u => u.NormalizedEmail == email, cancellationToken);
            }

            return null;
        }
    }
}
