using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.ReadingLists;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Features.Catalog;
using Inkarr.Features.Requests;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.ReadingLists;

public static class RequestReadingListEntry
{
    public sealed record Request(
        ReadingListEntryId Id,
        UserSummary Actor,
        EbookFormat PreferredFormat);

    public sealed record Response(RequestDto Request);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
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

            var entry = await db.ReadingListEntries
                .AsTracking()
                .FirstOrDefaultAsync(e => e.Id == request.Id, cancellationToken);
            if (entry is null)
            {
                return Error.NotFound("reading_list.not_found", "Reading list entry not found.");
            }

            if (entry.UserId != request.Actor.Id && !request.Actor.IsAdmin)
            {
                return Error.Forbidden("reading_list.forbidden", "Cannot request another user's reading list entry.");
            }

            var resolvedRef = await ResolveBookRefAsync(entry, cancellationToken);
            var now = clock.GetUtcNow();
            var existingReq = await db.Requests.AsTracking().FirstOrDefaultAsync(r => r.BookRef == resolvedRef, cancellationToken);
            if (existingReq is not null)
            {
                entry.LinkRequest(resolvedRef, existingReq.Id, now);
                await db.SaveChangesAsync(cancellationToken);
                return new Response(RequestDto.From(existingReq, request.Actor.Username, null, libraryPath.LibraryDirectory));
            }

            var created = BookRequest.Create(
                resolvedRef,
                entry.Title,
                entry.PrimaryAuthor,
                request.PreferredFormat,
                request.Actor.Id,
                request.Actor.AutoApprove,
                now,
                entry.Isbn13);
            if (created.IsError)
            {
                return created.Errors;
            }

            return await PersistAndDispatchAsync(entry, resolvedRef, created.Value, request.Actor, now, cancellationToken);
        }

        private async Task<ErrorOr<Response>> PersistAndDispatchAsync(
            ReadingListEntry entry,
            BookRef resolvedRef,
            BookRequest entity,
            UserSummary actor,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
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

            entry.LinkRequest(resolvedRef, entity.Id, now);
            await db.SaveChangesAsync(cancellationToken);
            var decider = entity.DecidedBy == actor.Id ? actor.Username : null;
            return new Response(RequestDto.From(entity, actor.Username, decider, libraryPath.LibraryDirectory));
        }

        private async Task<BookRef> ResolveBookRefAsync(ReadingListEntry entry, CancellationToken cancellationToken)
        {
            if (entry.MatchedBookRef is not null)
            {
                return entry.MatchedBookRef.Value;
            }

            var catCfg = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var query = !string.IsNullOrEmpty(entry.Isbn13) ? entry.Isbn13 : $"{entry.Title} {entry.PrimaryAuthor}".Trim();
            var found = await catalog.SearchAsync(catCfg, query, null, 3, cancellationToken);
            if (!found.IsError && found.Value.Count > 0)
            {
                return found.Value[0].Ref;
            }

            return BookRef.From($"manual:{Guid.NewGuid():N}");
        }
    }
}
