using ErrorOr;
using Inkarr.Domain.Books;

namespace Inkarr.Infrastructure.Catalog;

public interface ICatalogService
{
    Task<ErrorOr<IReadOnlyList<CatalogDiscoverRow>>> GetDiscoverRowsAsync(
        CatalogRuntimeConfig config,
        CancellationToken cancellationToken);

    Task<ErrorOr<IReadOnlyList<CatalogBook>>> SearchAsync(
        CatalogRuntimeConfig config,
        string query,
        string? genre,
        int limit,
        CancellationToken cancellationToken);

    Task<ErrorOr<IReadOnlyList<CatalogBook>>> ListByAsync(
        CatalogRuntimeConfig config,
        string kind,
        string name,
        int limit,
        CancellationToken cancellationToken);

    Task<ErrorOr<CatalogBook>> GetBookAsync(
        CatalogRuntimeConfig config,
        BookRef bookRef,
        CancellationToken cancellationToken);

    Task<ErrorOr<string>> TestHardcoverAsync(string token, CancellationToken cancellationToken);

    Task<ErrorOr<IReadOnlyList<CatalogBook>>> GetHardcoverWantToReadAsync(
        string token,
        int limit,
        CancellationToken cancellationToken);

    void InvalidateCache();
}
