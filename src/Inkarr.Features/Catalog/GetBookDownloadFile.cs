using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Library;
using Inkarr.Features.Requests;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Catalog;

public static class GetBookDownloadFile
{
    public sealed record Request(BookRef BookRef);

    public sealed record Response(string FullPath, string FileName, string ContentType);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        ILibraryService library,
        LibraryPathOptions libraryPath,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var reqCandidates = await db.Requests
                .AsNoTracking()
                .Where(r => r.BookRef == request.BookRef && r.Status != RequestStatus.Declined)
                .ToListAsync(cancellationToken);
            var reqEntity = reqCandidates
                .OrderByDescending(static r => r.CreatedAt)
                .FirstOrDefault();

            var fromRequest = LibraryFileResolver.TryResolveCandidate(
                libraryPath.LibraryDirectory,
                reqEntity?.ImportedFilePath,
                reqEntity?.Title ?? string.Empty,
                reqEntity?.PrimaryAuthor);
            if (fromRequest is not null)
            {
                return new Response(fromRequest.FullPath, fromRequest.FileName, fromRequest.ContentType);
            }

            var catalogCfg = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var bookResult = await catalog.GetBookAsync(catalogCfg, request.BookRef, cancellationToken);
            if (bookResult.IsError)
            {
                return Error.NotFound("file.not_found", "No downloadable eBook file was found for this title.");
            }

            var book = bookResult.Value;
            var libCfg = await RequestConfigLoader.LoadLibraryAsync(db, secrets, libraryPath, clock, cancellationToken);
            var libItems = await library.GetItemsAsync(libCfg, cancellationToken);
            var owned = library.FindMatch(libItems, book.Title, book.Authors, book.Isbn13);

            var localCache = string.Equals(libCfg.Settings.Provider, "LocalFolder", StringComparison.OrdinalIgnoreCase)
                ? libItems
                : (IReadOnlyList<LibraryItem>?)null;

            var resolved = LibraryFileResolver.Resolve(
                libraryPath.LibraryDirectory,
                library,
                book.Title,
                book.Authors,
                book.Isbn13,
                reqEntity,
                owned,
                ref localCache);

            return resolved is null
                ? Error.NotFound("file.not_found", "No downloadable eBook file was found in the library for this title.")
                : new Response(resolved.FullPath, resolved.FileName, resolved.ContentType);
        }
    }
}
