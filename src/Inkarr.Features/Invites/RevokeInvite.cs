using ErrorOr;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Invites;

public static class RevokeInvite
{
    public sealed record Request(InviteId Id);

    public sealed record Response(bool Revoked);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var invite = await db.Invites
                .AsTracking()
                .FirstOrDefaultAsync(i => i.Id == request.Id, cancellationToken);
            if (invite is null)
            {
                return Error.NotFound("invite.not_found", "Invite link not found.");
            }

            invite.Revoke();
            await db.SaveChangesAsync(cancellationToken);
            return new Response(Revoked: true);
        }
    }
}
