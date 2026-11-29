using Inkarr.Domain.Settings;

namespace Inkarr.Infrastructure.Catalog;

public sealed record CatalogRuntimeConfig(
    string HardcoverToken,
    string GoogleBooksApiKey,
    CatalogSettings Settings);
