using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Features.Catalog;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class CreateBookRequest
{
    public sealed record Request(
        UserSummary Actor,
        BookRef BookRef,
        EbookFormat PreferredFormat);

    public sealed record Response(RequestDto Request);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        IChaptarrClient chaptarr,
        IIndexerService indexers,
        IDownloadClientRouter downloadClients,
        ILibraryService library,
        LibraryPathOptions libraryPath,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (!request.Actor.CanRequest)
            {
                return Error.Forbidden("request.forbidden", "You do not have permission to request books.");
            }

            var catConfig = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var bookResult = await catalog.GetBookAsync(catConfig, request.BookRef, cancellationToken);
            if (bookResult.IsError)
            {
                return bookResult.Errors;
            }

            var book = bookResult.Value;
            var libConfig = await RequestConfigLoader.LoadLibraryAsync(db, secrets, libraryPath, clock, cancellationToken);
            var ownedItems = await library.GetItemsAsync(libConfig, cancellationToken);
            if (library.FindMatch(ownedItems, book.Title, book.Authors, book.Isbn13) is not null)
            {
                return Error.Conflict("request.already_available", "This book is already available in the library.");
            }

            var now = clock.GetUtcNow();
            var entityResult = await CreateOrReopenAsync(request, book, now, cancellationToken);
            if (entityResult.IsError)
            {
                return entityResult.Errors;
            }

            var entity = entityResult.Value;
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

        private async Task<ErrorOr<BookRequest>> CreateOrReopenAsync(
            Request request,
            CatalogBook book,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var existing = await db.Requests
                .AsTracking()
                .FirstOrDefaultAsync(r => r.BookRef == request.BookRef, cancellationToken);

            if (existing is not null)
            {
                var reopened = existing.Reopen(request.Actor.Id, request.PreferredFormat, request.Actor.AutoApprove, now);
                return reopened.IsError ? reopened.Errors : existing;
            }

            var author = book.Authors.Count > 0 ? book.Authors[0] : "Unknown";
            var created = BookRequest.Create(
                book.Ref,
                book.Title,
                author,
                request.PreferredFormat,
                request.Actor.Id,
                request.Actor.AutoApprove,
                now,
                book.Isbn13,
                book.CoverSmallUrl?.AbsoluteUri ?? book.CoverUrl?.AbsoluteUri);

            if (created.IsError)
            {
                return created.Errors;
            }

            db.Requests.Add(created.Value);
            return created.Value;
        }
    }
}
