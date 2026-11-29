using ErrorOr;
using FluentValidation;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Invites;

public static class RedeemInvite
{
    private const string RateBucket = "invite_redeem";
    private const int MaxPerHour = 10;
    private static readonly TimeSpan RateWindow = TimeSpan.FromHours(1);

    public sealed record Request(
        string RawToken,
        string Username,
        string? Email,
        string Password,
        string ClientIp);

    public sealed record Response(UserSummary User, string SessionToken);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(static x => x.RawToken).NotEmpty().Length(48);
            RuleFor(static x => x.Username).NotEmpty().MinimumLength(2).MaximumLength(64);
            RuleFor(static x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(256);
            RuleFor(static x => x.Email).EmailAddress().When(static x => !string.IsNullOrWhiteSpace(x.Email));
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
            if (rateLimiter.IsBlocked(RateBucket, request.ClientIp, MaxPerHour, RateWindow))
            {
                return Error.Custom(429, "invite.rate_limited", "Too many sign-up attempts. Try again later.");
            }

            rateLimiter.RecordAttempt(RateBucket, request.ClientIp, RateWindow);

            var hash = tokens.ComputeSha256Hex(request.RawToken);
            var invite = await db.Invites
                .AsTracking()
                .FirstOrDefaultAsync(i => i.TokenHash == hash, cancellationToken);
            if (invite is null)
            {
                return Error.NotFound("invite.invalid", "Invite link is invalid.");
            }

            var now = clock.GetUtcNow();
            var cleanName = request.Username.Trim();
            var normalized = cleanName.ToUpperInvariant();
            var exists = await db.Users
                .AsNoTracking()
                .AnyAsync(u => u.NormalizedUsername == normalized, cancellationToken);
            if (exists)
            {
                return Error.Conflict("user.username_taken", "That username is already taken.");
            }

            var redeemed = invite.Redeem(now);
            if (redeemed.IsError)
            {
                return redeemed.Errors;
            }

            var created = User.CreateMember(
                cleanName,
                request.Email,
                passwordHasher.Hash(request.Password),
                canRequest: true,
                autoApprove: false,
                manageRequests: false,
                now);
            if (created.IsError)
            {
                return created.Errors;
            }

            var user = created.Value;
            user.RecordLogin(now);
            var rawSession = tokens.GenerateHexToken(32);
            var session = UserSession.Create(user.Id, tokens.ComputeSha256Hex(rawSession), SetupOwner.SessionLifetime, now);

            db.Users.Add(user);
            db.Sessions.Add(session);
            await db.SaveChangesAsync(cancellationToken);

            return new Response(UserSummary.From(user), rawSession);
        }
    }
}
