using ErrorOr;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;

namespace Inkarr.Features.Catalog;

public static class GetDiscoverRows
{
    public sealed record Request;

    public sealed record DiscoverRowDto(
        string Id,
        string Title,
        string Kind,
        string? QueryName,
        IReadOnlyList<CatalogBookDto> Items,
        string? Error);

    public sealed record Response(
        string PrimaryProvider,
        IReadOnlyList<DiscoverRowDto> Rows);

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
            var config = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var rowsResult = await catalog.GetDiscoverRowsAsync(config, cancellationToken);
            if (rowsResult.IsError)
            {
                return rowsResult.Errors;
            }

            var output = new List<DiscoverRowDto>(rowsResult.Value.Count);
            foreach (var row in rowsResult.Value)
            {
                var items = await CatalogConfigLoader.AnnotateAsync(db, secrets, library, libraryPath, clock, row.Items, cancellationToken);
                output.Add(new DiscoverRowDto(row.Id, row.Title, row.Kind, row.QueryName, items, row.Error));
            }

            var provider = string.IsNullOrEmpty(config.HardcoverToken) ? "Open Library" : "Hardcover";
            return new Response(provider, output);
        }
    }
}
