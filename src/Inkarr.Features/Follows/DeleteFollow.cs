using ErrorOr;
using Inkarr.Domain.Follows;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Follows;

public static class DeleteFollow
{
    public sealed record Request(FollowId Id, UserSummary Actor);

    public sealed record Response(bool Deleted);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var entity = await db.Follows
                .AsTracking()
                .FirstOrDefaultAsync(f => f.Id == request.Id, cancellationToken);
            if (entity is null)
            {
                return Error.NotFound("follow.not_found", "Follow not found.");
            }

            if (entity.UserId != request.Actor.Id && !request.Actor.IsAdmin)
            {
                return Error.Forbidden("follow.forbidden", "You cannot delete another user's follow.");
            }

            db.Follows.Remove(entity);
            await db.SaveChangesAsync(cancellationToken);
            return new Response(true);
        }
    }
}
