using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class DeclineBookRequest
{
    public sealed record Request(RequestId Id, UserSummary Actor);

    public sealed record Response(RequestDto Request);

    public sealed class Handler(
        InkarrDbContext db,
        LibraryPathOptions libraryPath,
        TimeProvider clock) : IHandler<Request, Response>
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

            var declined = entity.Decline(request.Actor.Id, clock.GetUtcNow());
            if (declined.IsError)
            {
                return declined.Errors;
            }

            await db.SaveChangesAsync(cancellationToken);
            var requesterName = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == entity.RequestedBy)
                .Select(static u => u.Username)
                .FirstOrDefaultAsync(cancellationToken) ?? "Unknown";

            return new Response(RequestDto.From(entity, requesterName, request.Actor.Username, libraryPath.LibraryDirectory));
        }
    }
}
