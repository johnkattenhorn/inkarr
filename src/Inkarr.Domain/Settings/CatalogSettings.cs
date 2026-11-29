using ErrorOr;
using Inkarr.Domain.Books;

namespace Inkarr.Domain.Settings;

public sealed class CatalogSettings
{
    public const int SingletonId = 1;
    public const string DefaultDiscoverGenres = "Science Fiction, Fantasy, Mystery, Non-Fiction";

    private CatalogSettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public string HardcoverTokenProtected { get; private set; } = string.Empty;
    public string GoogleBooksApiKeyProtected { get; private set; } = string.Empty;
    public string ContentLanguage { get; private set; } = "EN";
    public string DiscoverGenresCsv { get; private set; } = DefaultDiscoverGenres;
    public string HiddenGenresCsv { get; private set; } = string.Empty;
    public int RowItems { get; private set; } = 20;
    public DateTimeOffset UpdatedAt { get; private set; }

    public static CatalogSettings CreateDefault(DateTimeOffset now) =>
        new() { Id = SingletonId, UpdatedAt = now };

    public IReadOnlyList<string> GetDiscoverGenres() => ParseCsv(DiscoverGenresCsv, maxCount: 12);

    public IReadOnlyList<string> GetHiddenGenres() => ParseCsv(HiddenGenresCsv, maxCount: 30);

    public bool IsHiddenByGenre(CatalogBook book)
    {
        var hidden = GetHiddenGenres();
        if (hidden.Count == 0 || book.Genres.Count == 0)
        {
            return false;
        }

        return book.Genres.Any(g =>
            hidden.Any(h => g.Contains(h, StringComparison.OrdinalIgnoreCase)));
    }

    public ErrorOr<Success> Update(
        string? protectedHardcoverToken,
        string? protectedGoogleBooksKey,
        string contentLanguage,
        IReadOnlyList<string> discoverGenres,
        IReadOnlyList<string> hiddenGenres,
        int rowItems,
        DateTimeOffset now)
    {
        if (rowItems is < 8 or > 50)
        {
            return Error.Validation("catalog.invalid_row_items", "Items per row must be between 8 and 50.");
        }

        var cleanLang = string.IsNullOrWhiteSpace(contentLanguage)
            ? "EN"
            : contentLanguage.Trim().ToUpperInvariant();
        if (cleanLang.Length > 16)
        {
            return Error.Validation("catalog.invalid_language", "Language code is too long.");
        }

        if (protectedHardcoverToken is not null)
        {
            HardcoverTokenProtected = protectedHardcoverToken;
        }

        if (protectedGoogleBooksKey is not null)
        {
            GoogleBooksApiKeyProtected = protectedGoogleBooksKey;
        }

        ContentLanguage = cleanLang;
        DiscoverGenresCsv = string.Join(", ", NormalizeList(discoverGenres, maxCount: 12));
        HiddenGenresCsv = string.Join(", ", NormalizeList(hiddenGenres, maxCount: 30));
        RowItems = rowItems;
        UpdatedAt = now;
        return Result.Success;
    }

    private static string[] ParseCsv(string csv, int maxCount) =>
        [
            .. csv.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(static x => x.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(maxCount),
        ];

    private static string[] NormalizeList(IReadOnlyList<string> items, int maxCount) =>
        [
            .. items.Select(static x => x.Trim())
                .Where(static x => x.Length > 0 && x.Length <= 80)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(maxCount),
        ];
}
