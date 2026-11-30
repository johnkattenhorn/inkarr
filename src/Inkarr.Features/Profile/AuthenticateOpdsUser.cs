using System.Security.Cryptography;
using System.Text;
using ErrorOr;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Profile;

public static class AuthenticateOpdsUser
{
    private const int MaxIpAttempts = 20;
    private const int MaxUserAttempts = 10;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    public sealed record Request(string Username, string Token, string RemoteIp);

    public sealed record Response(UserSummary User);

    public sealed class Handler(
        InkarrDbContext db,
        ITokenGenerator tokens,
        IRateLimiter rateLimiter) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var ipKey = string.IsNullOrWhiteSpace(request.RemoteIp) ? "unknown" : request.RemoteIp.Trim();
            var normalizedUser = request.Username.Trim().ToUpperInvariant();

            if (rateLimiter.IsBlocked("opds-ip", ipKey, MaxIpAttempts, Window)
                || (!string.IsNullOrEmpty(normalizedUser) && rateLimiter.IsBlocked("opds-user", normalizedUser, MaxUserAttempts, Window)))
            {
                return Error.Custom(429, "opds.rate_limited", "Too many failed OPDS authentication attempts. Try again later.");
            }

            if (string.IsNullOrEmpty(normalizedUser) || string.IsNullOrWhiteSpace(request.Token))
            {
                RecordFailure(ipKey, normalizedUser);
                return Error.Unauthorized("opds.unauthorized", "Invalid OPDS credentials.");
            }

            var user = await db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.NormalizedUsername == normalizedUser, cancellationToken);
            if (user is null || user.IsDisabled)
            {
                RecordFailure(ipKey, normalizedUser);
                return Error.Unauthorized("opds.unauthorized", "Invalid OPDS credentials.");
            }

            var profile = await db.ReaderProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == user.Id, cancellationToken);
            if (profile is null || string.IsNullOrEmpty(profile.OpdsTokenHash))
            {
                RecordFailure(ipKey, normalizedUser);
                return Error.Unauthorized("opds.unauthorized", "Invalid OPDS credentials.");
            }

            var presentedHash = tokens.ComputeSha256Hex(request.Token.Trim());
            var presentedBytes = Encoding.UTF8.GetBytes(presentedHash);
            var storedBytes = Encoding.UTF8.GetBytes(profile.OpdsTokenHash);
            if (presentedBytes.Length != storedBytes.Length
                || !CryptographicOperations.FixedTimeEquals(presentedBytes, storedBytes))
            {
                RecordFailure(ipKey, normalizedUser);
                return Error.Unauthorized("opds.unauthorized", "Invalid OPDS credentials.");
            }

            rateLimiter.Reset("opds-user", normalizedUser);
            return new Response(UserSummary.From(user));
        }

        private void RecordFailure(string ipKey, string normalizedUser)
        {
            rateLimiter.RecordAttempt("opds-ip", ipKey, Window);
            if (!string.IsNullOrEmpty(normalizedUser))
            {
                rateLimiter.RecordAttempt("opds-user", normalizedUser, Window);
            }
        }
    }
}
