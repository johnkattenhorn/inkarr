using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;

namespace Inkarr.Features.Requests;

public static class CreateManualBookRequest
{
    public sealed record Request(
        UserSummary Actor,
        string Title,
        string PrimaryAuthor,
        string? Isbn13,
        EbookFormat PreferredFormat);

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
            if (!request.Actor.CanRequest)
            {
                return Error.Forbidden("request.forbidden", "You do not have permission to request books.");
            }

            var manualRef = BookRef.From($"manual:{Guid.NewGuid():N}");
            var now = clock.GetUtcNow();
            var created = BookRequest.Create(
                manualRef,
                request.Title,
                request.PrimaryAuthor,
                request.PreferredFormat,
                request.Actor.Id,
                request.Actor.AutoApprove,
                now,
                request.Isbn13);

            if (created.IsError)
            {
                return created.Errors;
            }

            var entity = created.Value;
            db.Requests.Add(entity);

            if (entity.Status == RequestStatus.Searching)
            {
                await RequestConfigLoader.DispatchIfConfiguredAsync(
                    entity,
                    db,
                    secrets,
                    chaptarr,
                    indexers,
                    downloadClients,
                    clock,
                    cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            var decidedName = entity.DecidedBy == request.Actor.Id ? request.Actor.Username : null;
            return new Response(RequestDto.From(entity, request.Actor.Username, decidedName, libraryPath.LibraryDirectory));
        }
    }
}
