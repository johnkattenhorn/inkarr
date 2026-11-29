using ErrorOr;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Users;

public static class UpdateUserAccess
{
    public sealed record Request(
        UserId TargetUserId,
        UserRole Role,
        bool CanRequest,
        bool AutoApprove,
        bool ManageRequests,
        bool IsDisabled);

    public sealed record Response(UserSummary User);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var user = await db.Users
                .AsTracking()
                .FirstOrDefaultAsync(u => u.Id == request.TargetUserId, cancellationToken);
            if (user is null)
            {
                return Error.NotFound("user.not_found", "User not found.");
            }

            var updated = user.UpdateAccess(
                request.Role,
                request.CanRequest,
                request.AutoApprove,
                request.ManageRequests,
                request.IsDisabled);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            if (user.IsDisabled)
            {
                await db.Sessions
                    .Where(s => s.UserId == user.Id)
                    .ExecuteDeleteAsync(cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(UserSummary.From(user));
        }
    }
}
