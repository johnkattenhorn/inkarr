using ErrorOr;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Auth;

public static class ResolveSession
{
    public sealed record Request(string RawToken);

    public sealed record Response(UserSummary User);

    public sealed class Handler(
        InkarrDbContext db,
        ITokenGenerator tokens,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.RawToken))
            {
                return Error.Unauthorized("auth.no_session", "No active session.");
            }

            var hash = tokens.ComputeSha256Hex(request.RawToken);
            var now = clock.GetUtcNow();

            var session = await db.Sessions
                .AsTracking()
                .FirstOrDefaultAsync(s => s.TokenHash == hash, cancellationToken);

            if (session is null || session.IsExpired(now))
            {
                return Error.Unauthorized("auth.session_expired", "Session has expired.");
            }

            var user = await db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == session.UserId, cancellationToken);

            if (user is null || user.IsDisabled)
            {
                return Error.Unauthorized("auth.account_disabled", "Account is unavailable.");
            }

            if (session.TrySlide(SetupOwner.SessionLifetime, now))
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return new Response(UserSummary.From(user));
        }
    }
}
