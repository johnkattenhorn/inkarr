using ErrorOr;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Users;

public static class DeleteUser
{
    public sealed record Request(UserId TargetUserId, UserId ActorUserId);

    public sealed record Response(bool Deleted);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (request.TargetUserId == request.ActorUserId)
            {
                return Error.Validation("user.cannot_delete_self", "You cannot delete your own account.");
            }

            var user = await db.Users
                .AsTracking()
                .FirstOrDefaultAsync(u => u.Id == request.TargetUserId, cancellationToken);
            if (user is null)
            {
                return Error.NotFound("user.not_found", "User not found.");
            }

            if (user.Role == UserRole.Owner)
            {
                return Error.Forbidden("user.cannot_delete_owner", "The owner account cannot be deleted.");
            }

            await db.Sessions
                .Where(s => s.UserId == user.Id)
                .ExecuteDeleteAsync(cancellationToken);

            await db.ReaderProfiles
                .Where(p => p.UserId == user.Id)
                .ExecuteDeleteAsync(cancellationToken);

            await db.ReadingProgress
                .Where(p => p.UserId == user.Id)
                .ExecuteDeleteAsync(cancellationToken);

            db.Users.Remove(user);
            await db.SaveChangesAsync(cancellationToken);

            return new Response(Deleted: true);
        }
    }
}
