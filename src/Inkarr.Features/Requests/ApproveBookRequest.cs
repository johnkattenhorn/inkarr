using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class ApproveBookRequest
{
    public sealed record Request(RequestId Id, UserSummary Actor);

    public sealed record Response(RequestDto Request);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IChaptarrClient chaptarr,
        IIndexerService indexers,
        IDownloadClientRouter downloadClients,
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

            var approved = entity.Approve(request.Actor.Id, clock.GetUtcNow());
            if (approved.IsError)
            {
                return approved.Errors;
            }

            await RequestConfigLoader.DispatchIfConfiguredAsync(
                entity,
                db,
                secrets,
                chaptarr,
                indexers,
                downloadClients,
                clock,
                cancellationToken);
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
