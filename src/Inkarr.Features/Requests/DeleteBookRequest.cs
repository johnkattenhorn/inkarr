using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class DeleteBookRequest
{
    public sealed record Request(RequestId Id, UserSummary Actor);

    public sealed record Response(bool Deleted);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var entity = await db.Requests
                .AsTracking()
                .FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
            if (entity is null)
            {
                return Error.NotFound("request.not_found", "Request not found.");
            }

            var isOwnPending = entity.RequestedBy == request.Actor.Id && entity.Status == RequestStatus.Pending;
            if (!request.Actor.ManageRequests && !isOwnPending)
            {
                return Error.Forbidden("request.delete_forbidden", "Only managers can delete this request.");
            }

            db.Requests.Remove(entity);
            await db.SaveChangesAsync(cancellationToken);
            return new Response(Deleted: true);
        }
    }
}
