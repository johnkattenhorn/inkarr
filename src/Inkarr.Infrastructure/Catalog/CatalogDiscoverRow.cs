using Inkarr.Domain.Books;

namespace Inkarr.Infrastructure.Catalog;

public sealed record CatalogDiscoverRow(
    string Id,
    string Title,
    string Kind,
    string? QueryName,
    IReadOnlyList<CatalogBook> Items,
    string? Error);
