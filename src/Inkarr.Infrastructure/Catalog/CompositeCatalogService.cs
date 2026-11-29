using System.Globalization;
using ErrorOr;
using Inkarr.Domain.Books;
using Microsoft.Extensions.Caching.Memory;

namespace Inkarr.Infrastructure.Catalog;

public sealed class CompositeCatalogService(
    HardcoverCatalogClient hardcover,
    OpenLibraryCatalogClient openLibrary,
    GoogleBooksCatalogClient googleBooks,
    IMemoryCache cache) : ICatalogService
{
    private long _cacheGeneration;

    public void InvalidateCache() => Interlocked.Increment(ref _cacheGeneration);

    public Task<ErrorOr<string>> TestHardcoverAsync(string token, CancellationToken cancellationToken) =>
        hardcover.TestTokenAsync(token, cancellationToken);

    public Task<ErrorOr<IReadOnlyList<CatalogBook>>> GetHardcoverWantToReadAsync(
        string token,
        int limit,
        CancellationToken cancellationToken) =>
        hardcover.GetWantToReadAsync(token, limit, cancellationToken);

    public async Task<ErrorOr<IReadOnlyList<CatalogDiscoverRow>>> GetDiscoverRowsAsync(
        CatalogRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var key = CacheKey($"discover:{config.Settings.ContentLanguage}:{config.Settings.RowItems}:{config.Settings.DiscoverGenresCsv}:{config.Settings.HiddenGenresCsv}:{!string.IsNullOrEmpty(config.HardcoverToken)}");
        if (cache.TryGetValue(key, out IReadOnlyList<CatalogDiscoverRow>? cached) && cached is not null)
        {
            return ErrorOrFactory.From(cached);
        }

        var genres = config.Settings.GetDiscoverGenres();
        var jobs = new List<(int Index, Func<CancellationToken, Task<CatalogDiscoverRow>> Run)>(2 + genres.Count)
        {
            (0, ct => BuildRowAsync("popular", "Popular now", "popular", null, config, filterHidden: true, () => FetchPopularAsync(config, ct))),
            (1, ct => BuildRowAsync("new", "New releases", "new", null, config, filterHidden: true, () => FetchNewReleasesAsync(config, ct))),
        };

        for (var i = 0; i < genres.Count; i++)
        {
            var genre = genres[i];
            var rowId = string.Create(CultureInfo.InvariantCulture, $"genre-{i}");
            jobs.Add((2 + i, ct => BuildRowAsync(
                rowId,
                genre,
                "genre",
                genre,
                config,
                filterHidden: false,
                () => FetchGenreAsync(config, genre, config.Settings.RowItems, ct))));
        }

        var rows = new CatalogDiscoverRow[jobs.Count];
        await Parallel.ForEachAsync(
            jobs,
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken },
            async (job, ct) => rows[job.Index] = await job.Run(ct));

        IReadOnlyList<CatalogDiscoverRow> result = rows;
        cache.Set(key, result, TimeSpan.FromMinutes(15));
        return ErrorOrFactory.From(result);
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> SearchAsync(
        CatalogRuntimeConfig config,
        string query,
        string? genre,
        int limit,
        CancellationToken cancellationToken)
    {
        var cleanQuery = query.Trim();
        var cleanGenre = genre?.Trim();
        var key = CacheKey($"search:{cleanQuery}:{cleanGenre}:{limit}:{!string.IsNullOrEmpty(config.HardcoverToken)}");
        if (cache.TryGetValue(key, out IReadOnlyList<CatalogBook>? cached) && cached is not null)
        {
            return ErrorOrFactory.From(cached);
        }

        if (!string.IsNullOrEmpty(config.HardcoverToken) && string.IsNullOrEmpty(cleanGenre) && cleanQuery.Length > 0)
        {
            var hc = await hardcover.SearchAsync(config.HardcoverToken, cleanQuery, limit, cancellationToken);
            if (!hc.IsError && hc.Value.Count > 0)
            {
                cache.Set(key, hc.Value, TimeSpan.FromMinutes(10));
                return hc;
            }
        }

        var ol = await openLibrary.SearchAsync(cleanQuery, cleanGenre, limit, cancellationToken);
        if (!ol.IsError && ol.Value.Count > 0)
        {
            cache.Set(key, ol.Value, TimeSpan.FromMinutes(10));
            return ol;
        }

        var gbQuery = string.IsNullOrEmpty(cleanGenre) ? cleanQuery : $"{cleanQuery} subject:{cleanGenre}".Trim();
        var gb = await googleBooks.SearchAsync(gbQuery, config.GoogleBooksApiKey, limit, cancellationToken);
        if (!gb.IsError)
        {
            cache.Set(key, gb.Value, TimeSpan.FromMinutes(10));
            return gb;
        }

        return ol.IsError ? ol : gb;
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> ListByAsync(
        CatalogRuntimeConfig config,
        string kind,
        string name,
        int limit,
        CancellationToken cancellationToken)
    {
        var cleanKind = kind.Trim().ToUpperInvariant();
        var cleanName = name.Trim();
        var key = CacheKey($"list:{cleanKind}:{cleanName}:{limit}:{!string.IsNullOrEmpty(config.HardcoverToken)}");
        if (cache.TryGetValue(key, out IReadOnlyList<CatalogBook>? cached) && cached is not null)
        {
            return ErrorOrFactory.From(cached);
        }

        ErrorOr<IReadOnlyList<CatalogBook>> result;
        if (string.Equals(cleanKind, "POPULAR", StringComparison.Ordinal))
        {
            result = await FetchPopularAsync(config, cancellationToken);
        }
        else if (string.Equals(cleanKind, "NEW", StringComparison.Ordinal))
        {
            result = await FetchNewReleasesAsync(config, cancellationToken);
        }
        else if (string.Equals(cleanKind, "GENRE", StringComparison.Ordinal))
        {
            result = await FetchGenreAsync(config, cleanName, limit, cancellationToken);
        }
        else if (!string.IsNullOrEmpty(config.HardcoverToken))
        {
            var hc = await hardcover.ListByAsync(config.HardcoverToken, cleanKind, cleanName, limit, cancellationToken);
            result = !hc.IsError && hc.Value.Count > 0
                ? hc
                : await FallbackListAsync(config, cleanKind, cleanName, limit, cancellationToken);
        }
        else
        {
            result = await FallbackListAsync(config, cleanKind, cleanName, limit, cancellationToken);
        }

        if (!result.IsError)
        {
            cache.Set(key, result.Value, TimeSpan.FromMinutes(10));
        }

        return result;
    }

    public async Task<ErrorOr<CatalogBook>> GetBookAsync(
        CatalogRuntimeConfig config,
        BookRef bookRef,
        CancellationToken cancellationToken)
    {
        var key = CacheKey($"book:{bookRef.Value}");
        if (cache.TryGetValue(key, out CatalogBook? cached) && cached is not null)
        {
            return cached;
        }

        var parts = bookRef.Value.Split(':', 2);
        var prefix = parts[0];
        var id = parts[1];

        ErrorOr<CatalogBook> result;
        if (string.Equals(prefix, "hc", StringComparison.Ordinal))
        {
            if (string.IsNullOrEmpty(config.HardcoverToken))
            {
                return Error.Validation("hardcover.not_configured", "Configure a Hardcover API token in Settings to view Hardcover books.");
            }

            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var hcId))
            {
                return Error.NotFound("book.not_found", "Invalid Hardcover book ID.");
            }

            result = await hardcover.GetBookAsync(config.HardcoverToken, hcId, cancellationToken);
        }
        else if (string.Equals(prefix, "ol", StringComparison.Ordinal))
        {
            result = await openLibrary.GetBookAsync(id, cancellationToken);
        }
        else if (string.Equals(prefix, "gb", StringComparison.Ordinal))
        {
            result = await googleBooks.GetBookAsync(id, config.GoogleBooksApiKey, cancellationToken);
        }
        else
        {
            return Error.NotFound("book.not_found", "Unknown catalog source.");
        }

        if (!result.IsError)
        {
            cache.Set(key, result.Value, TimeSpan.FromMinutes(60));
        }

        return result;
    }

    private async Task<ErrorOr<IReadOnlyList<CatalogBook>>> FetchPopularAsync(CatalogRuntimeConfig config, CancellationToken cancellationToken)
    {
        var limit = config.Settings.RowItems;
        if (!string.IsNullOrEmpty(config.HardcoverToken))
        {
            var hc = await hardcover.GetPopularAsync(config.HardcoverToken, limit + 10, cancellationToken);
            if (!hc.IsError && hc.Value.Count > 0)
            {
                return hc;
            }
        }

        var ol = await openLibrary.GetTrendingAsync(limit + 10, cancellationToken);
        if (!ol.IsError && ol.Value.Count > 0)
        {
            return ol;
        }

        return await googleBooks.SearchAsync("bestseller fiction", config.GoogleBooksApiKey, limit, cancellationToken);
    }

    private async Task<ErrorOr<IReadOnlyList<CatalogBook>>> FetchNewReleasesAsync(CatalogRuntimeConfig config, CancellationToken cancellationToken)
    {
        var limit = config.Settings.RowItems;
        if (!string.IsNullOrEmpty(config.HardcoverToken))
        {
            var hc = await hardcover.GetNewReleasesAsync(config.HardcoverToken, limit + 10, cancellationToken);
            if (!hc.IsError && hc.Value.Count > 0)
            {
                return hc;
            }
        }

        var ol = await openLibrary.SearchAsync("new releases 2026", genre: null, limit + 10, cancellationToken);
        if (!ol.IsError && ol.Value.Count > 0)
        {
            return ol;
        }

        return await googleBooks.SearchAsync("fiction 2026", config.GoogleBooksApiKey, limit, cancellationToken);
    }

    private async Task<ErrorOr<IReadOnlyList<CatalogBook>>> FetchGenreAsync(
        CatalogRuntimeConfig config,
        string genre,
        int limit,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(config.HardcoverToken))
        {
            var hc = await hardcover.SearchAsync(config.HardcoverToken, genre, limit, cancellationToken);
            if (!hc.IsError && hc.Value.Count > 0)
            {
                return hc;
            }
        }

        var ol = await openLibrary.GetBySubjectAsync(genre, limit, cancellationToken);
        if (!ol.IsError && ol.Value.Count > 0)
        {
            return ol;
        }

        return await googleBooks.SearchAsync($"subject:{genre}", config.GoogleBooksApiKey, limit, cancellationToken);
    }

    private async Task<ErrorOr<IReadOnlyList<CatalogBook>>> FallbackListAsync(
        CatalogRuntimeConfig config,
        string kind,
        string name,
        int limit,
        CancellationToken cancellationToken)
    {
        if (string.Equals(kind, "AUTHOR", StringComparison.OrdinalIgnoreCase))
        {
            var ol = await openLibrary.ListByAuthorAsync(name, limit, cancellationToken);
            if (!ol.IsError && ol.Value.Count > 0)
            {
                return ol;
            }

            return await googleBooks.SearchAsync($"inauthor:{name}", config.GoogleBooksApiKey, limit, cancellationToken);
        }

        var olSearch = await openLibrary.SearchAsync(name, genre: null, limit, cancellationToken);
        if (!olSearch.IsError && olSearch.Value.Count > 0)
        {
            return olSearch;
        }

        return await googleBooks.SearchAsync(name, config.GoogleBooksApiKey, limit, cancellationToken);
    }

    private static async Task<CatalogDiscoverRow> BuildRowAsync(
        string id,
        string title,
        string kind,
        string? queryName,
        CatalogRuntimeConfig config,
        bool filterHidden,
        Func<Task<ErrorOr<IReadOnlyList<CatalogBook>>>> fetch)
    {
        var result = await fetch();
        if (result.IsError)
        {
            return new CatalogDiscoverRow(id, title, kind, queryName, [], result.FirstError.Description);
        }

        CatalogBook[] items = filterHidden
            ? [.. result.Value.Where(b => !config.Settings.IsHiddenByGenre(b)).Take(config.Settings.RowItems)]
            : [.. result.Value.Take(config.Settings.RowItems)];

        return new CatalogDiscoverRow(id, title, kind, queryName, items, Error: null);
    }

    private string CacheKey(string suffix) =>
        string.Create(CultureInfo.InvariantCulture, $"catalog:{Interlocked.Read(ref _cacheGeneration)}:{suffix}");
}
