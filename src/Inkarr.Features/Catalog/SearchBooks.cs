using ErrorOr;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;

namespace Inkarr.Features.Catalog;

public static class SearchBooks
{
    public sealed record Request(string Query, string? Genre, int Limit = 30);

    public sealed record Response(IReadOnlyList<CatalogBookDto> Items);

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
            if (string.IsNullOrWhiteSpace(request.Query) && string.IsNullOrWhiteSpace(request.Genre))
            {
                return new Response([]);
            }

            var config = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var result = await catalog.SearchAsync(
                config,
                request.Query ?? string.Empty,
                request.Genre,
                Math.Clamp(request.Limit, 1, 50),
                cancellationToken);
            if (result.IsError)
            {
                return result.Errors;
            }

            var items = await CatalogConfigLoader.AnnotateAsync(db, secrets, library, libraryPath, clock, result.Value, cancellationToken);
            return new Response(items);
        }
    }
}
