using ErrorOr;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Invites;

public static class GetInviteInfo
{
    public sealed record Request(string RawToken);

    public sealed record Response(bool Valid, string Label, DateTimeOffset? ExpiresAt);

    public sealed class Handler(
        InkarrDbContext db,
        ITokenGenerator tokens,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.RawToken) || request.RawToken.Length != 48)
            {
                return new Response(Valid: false, string.Empty, ExpiresAt: null);
            }

            var hash = tokens.ComputeSha256Hex(request.RawToken);
            var invite = await db.Invites
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.TokenHash == hash, cancellationToken);

            if (invite is null || !invite.IsUsable(clock.GetUtcNow()))
            {
                return new Response(Valid: false, string.Empty, ExpiresAt: null);
            }

            return new Response(Valid: true, invite.Label, invite.ExpiresAt);
        }
    }
}
