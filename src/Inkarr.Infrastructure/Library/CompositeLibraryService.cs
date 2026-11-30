using System.Globalization;
using ErrorOr;
using Inkarr.Domain.Scoring;
using Microsoft.Extensions.Caching.Memory;

namespace Inkarr.Infrastructure.Library;

public sealed class CompositeLibraryService(
    BookLoreLibraryClient bookLore,
    AudiobookshelfLibraryClient audiobookshelf,
    KavitaLibraryClient kavita,
    IMemoryCache cache) : ILibraryService
{
    private long _generation;

    public void InvalidateCache() => Interlocked.Increment(ref _generation);

    public async Task<IReadOnlyList<LibraryItem>> GetItemsAsync(
        LibraryRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var provider = config.Settings.Provider;
        if (string.Equals(provider, "None", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var key = string.Create(
            CultureInfo.InvariantCulture,
            $"library:{Interlocked.Read(ref _generation)}:{provider}:{config.Settings.ServerAddress}:{config.Settings.LibraryId}:{config.LibraryDirectory}");
        if (cache.TryGetValue(key, out IReadOnlyList<LibraryItem>? cached) && cached is not null)
        {
            return cached;
        }

        IReadOnlyList<LibraryItem> items;
        if (string.Equals(provider, "BookLore", StringComparison.OrdinalIgnoreCase))
        {
            var res = await bookLore.FetchItemsAsync(config, cancellationToken);
            items = res.IsError ? [] : res.Value;
        }
        else if (string.Equals(provider, "Audiobookshelf", StringComparison.OrdinalIgnoreCase))
        {
            var res = await audiobookshelf.FetchItemsAsync(config, cancellationToken);
            items = res.IsError ? [] : res.Value;
        }
        else if (string.Equals(provider, "Kavita", StringComparison.OrdinalIgnoreCase))
        {
            var res = await kavita.FetchItemsAsync(config, cancellationToken);
            items = res.IsError ? [] : res.Value;
        }
        else
        {
            items = LocalFolderLibraryScanner.Scan(config.LibraryDirectory);
        }

        cache.Set(key, items, TimeSpan.FromSeconds(60));
        return items;
    }

    public async Task<ErrorOr<LibraryTestResult>> TestConnectionAsync(
        LibraryRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var provider = config.Settings.Provider;
        if (string.Equals(provider, "None", StringComparison.OrdinalIgnoreCase))
        {
            return new LibraryTestResult("None", "Library integration disabled.", 0);
        }

        if (string.Equals(provider, "BookLore", StringComparison.OrdinalIgnoreCase))
        {
            var res = await bookLore.FetchItemsAsync(config, cancellationToken);
            return res.IsError
                ? res.Errors
                : new LibraryTestResult("BookLore", "Connected to BookLore.", res.Value.Count);
        }

        if (string.Equals(provider, "Audiobookshelf", StringComparison.OrdinalIgnoreCase))
        {
            var res = await audiobookshelf.FetchItemsAsync(config, cancellationToken);
            return res.IsError
                ? res.Errors
                : new LibraryTestResult("Audiobookshelf", "Connected to Audiobookshelf.", res.Value.Count);
        }

        if (string.Equals(provider, "Kavita", StringComparison.OrdinalIgnoreCase))
        {
            var res = await kavita.FetchItemsAsync(config, cancellationToken);
            return res.IsError
                ? res.Errors
                : new LibraryTestResult("Kavita", "Connected to Kavita.", res.Value.Count);
        }

        if (!Directory.Exists(config.LibraryDirectory))
        {
            return Error.Validation("library.dir_missing", $"Library folder does not exist: {config.LibraryDirectory}");
        }

        var local = LocalFolderLibraryScanner.Scan(config.LibraryDirectory);
        return new LibraryTestResult("LocalFolder", $"Scanning {config.LibraryDirectory}", local.Count);
    }

    public async Task TriggerScanAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken)
    {
        InvalidateCache();
        if (string.Equals(config.Settings.Provider, "BookLore", StringComparison.OrdinalIgnoreCase))
        {
            await bookLore.TriggerScanAsync(config, cancellationToken);
        }
        else if (string.Equals(config.Settings.Provider, "Audiobookshelf", StringComparison.OrdinalIgnoreCase))
        {
            await audiobookshelf.TriggerScanAsync(config, cancellationToken);
        }
        else if (string.Equals(config.Settings.Provider, "Kavita", StringComparison.OrdinalIgnoreCase))
        {
            await kavita.TriggerScanAsync(config, cancellationToken);
        }
    }

    public LibraryItem? FindMatch(
        IReadOnlyList<LibraryItem> items,
        string title,
        IReadOnlyList<string> authors,
        string? isbn13)
    {
        if (items.Count == 0)
        {
            return null;
        }

        var cleanIsbn = isbn13?.Replace("-", string.Empty, StringComparison.Ordinal).Trim();
        if (!string.IsNullOrEmpty(cleanIsbn))
        {
            var byIsbn = items.FirstOrDefault(i =>
                !string.IsNullOrEmpty(i.Isbn13)
                && string.Equals(i.Isbn13.Replace("-", string.Empty, StringComparison.Ordinal).Trim(), cleanIsbn, StringComparison.OrdinalIgnoreCase));
            if (byIsbn is not null)
            {
                return byIsbn;
            }
        }

        var wantTitle = ReleaseScorer.Normalize(title);
        if (wantTitle.Length == 0)
        {
            return null;
        }

        var authorLastNames = authors
            .Select(static a => ReleaseScorer.Normalize(a).Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault())
            .Where(static n => !string.IsNullOrEmpty(n))
            .ToArray();

        return items.FirstOrDefault(i =>
        {
            var itemTitle = ReleaseScorer.Normalize(i.Title);
            var titleMatches = string.Equals(itemTitle, wantTitle, StringComparison.Ordinal)
                || itemTitle.StartsWith(wantTitle + " ", StringComparison.Ordinal)
                || wantTitle.StartsWith(itemTitle + " ", StringComparison.Ordinal);
            if (!titleMatches)
            {
                return false;
            }

            if (authorLastNames.Length == 0 || string.IsNullOrWhiteSpace(i.Author))
            {
                return string.Equals(itemTitle, wantTitle, StringComparison.Ordinal);
            }

            var itemAuthorWords = ReleaseScorer.Normalize(i.Author).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return authorLastNames.Any(last => itemAuthorWords.Contains(last, StringComparer.Ordinal));
        });
    }
}
