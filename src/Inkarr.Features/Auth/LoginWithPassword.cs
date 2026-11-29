using ErrorOr;
using FluentValidation;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Auth;

public static class LoginWithPassword
{
    private const string RateBucket = "login";
    private const int MaxFailures = 8;
    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(15);

    public sealed record Request(string Username, string Password, string ClientIp);

    public sealed record Response(UserSummary User, string SessionToken);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(static x => x.Username).NotEmpty().MaximumLength(64);
            RuleFor(static x => x.Password).NotEmpty().MaximumLength(256);
        }
    }

    public sealed class Handler(
        InkarrDbContext db,
        IPasswordHasher passwordHasher,
        ITokenGenerator tokens,
        IRateLimiter rateLimiter,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (rateLimiter.IsBlocked(RateBucket, request.ClientIp, MaxFailures, RateWindow))
            {
                return Error.Custom(429, "auth.rate_limited", "Too many failed sign-in attempts. Try again later.");
            }

            var normalized = request.Username.Trim().ToUpperInvariant();
            var user = await db.Users
                .AsTracking()
                .FirstOrDefaultAsync(u => u.NormalizedUsername == normalized, cancellationToken);

            if (user is null || string.IsNullOrEmpty(user.PasswordHash)
                || !passwordHasher.Verify(request.Password, user.PasswordHash))
            {
                rateLimiter.RecordAttempt(RateBucket, request.ClientIp, RateWindow);
                return Error.Unauthorized("auth.invalid_credentials", "Invalid username or password.");
            }

            if (user.IsDisabled)
            {
                return Error.Forbidden("auth.account_disabled", "This account has been disabled.");
            }

            var now = clock.GetUtcNow();
            rateLimiter.Reset(RateBucket, request.ClientIp);
            user.RecordLogin(now);

            var rawToken = tokens.GenerateHexToken(32);
            var session = UserSession.Create(user.Id, tokens.ComputeSha256Hex(rawToken), SetupOwner.SessionLifetime, now);
            db.Sessions.Add(session);
            await db.SaveChangesAsync(cancellationToken);

            return new Response(UserSummary.From(user), rawToken);
        }
    }
}
