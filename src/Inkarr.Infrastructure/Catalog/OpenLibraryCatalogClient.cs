using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ErrorOr;
using Inkarr.Domain.Books;

namespace Inkarr.Infrastructure.Catalog;

public sealed partial class OpenLibraryCatalogClient(IHttpClientFactory httpClientFactory)
{
    public const string HttpClientName = "openlibrary";
    private const string BaseUrl = "https://openlibrary.org";

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> SearchAsync(
        string query,
        string? genre,
        int limit,
        CancellationToken cancellationToken)
    {
        var capped = Math.Clamp(limit, 1, 50);
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(query))
        {
            parts.Add($"q={Uri.EscapeDataString(query.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(genre))
        {
            parts.Add($"subject={Uri.EscapeDataString(genre.Trim())}");
        }

        parts.Add($"limit={capped.ToString(CultureInfo.InvariantCulture)}");
        parts.Add("fields=key,title,subtitle,author_name,first_publish_year,isbn,cover_i,number_of_pages_median,publisher,language,subject,ratings_average");
        var uri = new Uri($"{BaseUrl}/search.json?{string.Join('&', parts)}", UriKind.Absolute);

        var doc = await GetJsonAsync(uri, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            return ParseSearchDocs(doc.Value.RootElement, "docs");
        }
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> GetTrendingAsync(int limit, CancellationToken cancellationToken)
    {
        var capped = Math.Clamp(limit, 1, 50);
        var uri = new Uri($"{BaseUrl}/trending/weekly.json?limit={capped.ToString(CultureInfo.InvariantCulture)}", UriKind.Absolute);
        var doc = await GetJsonAsync(uri, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            return ParseSearchDocs(doc.Value.RootElement, "works");
        }
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> GetBySubjectAsync(string genre, int limit, CancellationToken cancellationToken)
    {
        var slug = SubjectSlug(genre);
        if (slug.Length == 0)
        {
            return Array.Empty<CatalogBook>();
        }

        var capped = Math.Clamp(limit, 1, 50);
        var uri = new Uri($"{BaseUrl}/subjects/{Uri.EscapeDataString(slug)}.json?limit={capped.ToString(CultureInfo.InvariantCulture)}", UriKind.Absolute);
        var doc = await GetJsonAsync(uri, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            return ParseSubjectWorks(doc.Value.RootElement);
        }
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> ListByAuthorAsync(string author, int limit, CancellationToken cancellationToken)
    {
        var capped = Math.Clamp(limit, 1, 50);
        var uri = new Uri(
            $"{BaseUrl}/search.json?author={Uri.EscapeDataString(author.Trim())}&limit={capped.ToString(CultureInfo.InvariantCulture)}&fields=key,title,subtitle,author_name,first_publish_year,isbn,cover_i,number_of_pages_median,publisher,language,subject,ratings_average",
            UriKind.Absolute);
        var doc = await GetJsonAsync(uri, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            return ParseSearchDocs(doc.Value.RootElement, "docs");
        }
    }

    public async Task<ErrorOr<CatalogBook>> GetBookAsync(string workId, CancellationToken cancellationToken)
    {
        var cleanId = workId.Trim();
        var workUri = new Uri($"{BaseUrl}/works/{Uri.EscapeDataString(cleanId)}.json", UriKind.Absolute);
        var workDoc = await GetJsonAsync(workUri, cancellationToken);
        if (workDoc.IsError)
        {
            return workDoc.Errors;
        }

        using (workDoc.Value)
        {
            var root = workDoc.Value.RootElement;
            var title = ReadString(root, "title");
            if (string.IsNullOrEmpty(title) || !BookRef.TryFrom($"ol:{cleanId}", out var bookRef))
            {
                return Error.NotFound("book.not_found", "Book not found on Open Library.");
            }

            var description = ReadDescription(root);
            var coverId = ReadFirstCoverId(root);
            var genres = ReadStringArray(root, "subjects").Take(6).ToArray();
            var editionMeta = await TryFetchEditionMetaAsync(cleanId, cancellationToken);

            return new CatalogBook(
                bookRef,
                title,
                ReadString(root, "subtitle"),
                editionMeta.Authors,
                [],
                editionMeta.Isbn13,
                editionMeta.Isbn10,
                editionMeta.Pages,
                ReadString(root, "first_publish_date") ?? editionMeta.PublishDate,
                editionMeta.Language,
                editionMeta.Publisher,
                description,
                genres,
                CoverUrl(coverId, "L"),
                CoverUrl(coverId, "M"),
                Rating: null,
                CatalogUri.TryParseHttp($"{BaseUrl}/works/{cleanId}"),
                "Open Library");
        }
    }

    private async Task<EditionMeta> TryFetchEditionMetaAsync(string workId, CancellationToken cancellationToken)
    {
        var uri = new Uri($"{BaseUrl}/works/{Uri.EscapeDataString(workId)}/editions.json?limit=5", UriKind.Absolute);
        var doc = await GetJsonAsync(uri, cancellationToken);
        if (doc.IsError)
        {
            return new EditionMeta([], null, null, null, null, null, null);
        }

        using (doc.Value)
        {
            if (!doc.Value.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
            {
                return new EditionMeta([], null, null, null, null, null, null);
            }

            string? isbn13 = null;
            string? isbn10 = null;
            string? publisher = null;
            string? publishDate = null;
            int? pages = null;
            foreach (var entry in entries.EnumerateArray())
            {
                isbn13 ??= ReadStringArray(entry, "isbn_13").FirstOrDefault();
                isbn10 ??= ReadStringArray(entry, "isbn_10").FirstOrDefault();
                publisher ??= ReadStringArray(entry, "publishers").FirstOrDefault();
                publishDate ??= ReadString(entry, "publish_date");
                pages ??= ReadInt(entry, "number_of_pages");
            }

            return new EditionMeta([], isbn13, isbn10, pages, publisher, publishDate, null);
        }
    }

    private async Task<ErrorOr<JsonDocument>> GetJsonAsync(Uri uri, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.UserAgent.ParseAdd("Inkarr/0.1 (+https://github.com/johnkattenhorn/inkarr)");
            using var response = await client.SendAsync(req, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return Error.NotFound("book.not_found", "Book not found on Open Library.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("openlibrary.http_error", "Open Library returned an error.");
            }

            return await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("openlibrary.unreachable", "Unable to reach Open Library.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("openlibrary.timeout", "Open Library request timed out.");
        }
    }

    private static List<CatalogBook> ParseSearchDocs(JsonElement root, string arrayProp)
    {
        if (!root.TryGetProperty(arrayProp, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<CatalogBook>();
        foreach (var item in arr.EnumerateArray())
        {
            var key = ReadString(item, "key");
            var workId = ExtractWorkId(key);
            var title = ReadString(item, "title");
            if (string.IsNullOrEmpty(workId) || string.IsNullOrEmpty(title) || !BookRef.TryFrom($"ol:{workId}", out var bookRef))
            {
                continue;
            }

            var isbns = ReadStringArray(item, "isbn");
            var coverId = ReadInt(item, "cover_i");
            var year = ReadInt(item, "first_publish_year");
            list.Add(new CatalogBook(
                bookRef,
                title,
                ReadString(item, "subtitle"),
                ReadStringArray(item, "author_name"),
                [],
                isbns.FirstOrDefault(static x => x.Length == 13),
                isbns.FirstOrDefault(static x => x.Length == 10),
                ReadInt(item, "number_of_pages_median"),
                year?.ToString(CultureInfo.InvariantCulture),
                ReadStringArray(item, "language").FirstOrDefault(),
                ReadStringArray(item, "publisher").FirstOrDefault(),
                Description: null,
                [.. ReadStringArray(item, "subject").Take(5)],
                CoverUrl(coverId, "L"),
                CoverUrl(coverId, "M"),
                ReadDouble(item, "ratings_average"),
                CatalogUri.TryParseHttp($"{BaseUrl}/works/{workId}"),
                "Open Library"));
        }

        return list;
    }

    private static List<CatalogBook> ParseSubjectWorks(JsonElement root)
    {
        if (!root.TryGetProperty("works", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<CatalogBook>();
        foreach (var item in arr.EnumerateArray())
        {
            var workId = ExtractWorkId(ReadString(item, "key"));
            var title = ReadString(item, "title");
            if (string.IsNullOrEmpty(workId) || string.IsNullOrEmpty(title) || !BookRef.TryFrom($"ol:{workId}", out var bookRef))
            {
                continue;
            }

            var authors = item.TryGetProperty("authors", out var aArr) && aArr.ValueKind == JsonValueKind.Array
                ? aArr.EnumerateArray().Select(static a => ReadString(a, "name")).Where(static n => !string.IsNullOrEmpty(n)).Select(static n => n!).ToArray()
                : [];
            var coverId = ReadInt(item, "cover_id");
            var year = ReadInt(item, "first_publish_year");
            list.Add(new CatalogBook(
                bookRef,
                title,
                Subtitle: null,
                authors,
                [],
                Isbn13: null,
                Isbn10: null,
                Pages: null,
                year?.ToString(CultureInfo.InvariantCulture),
                Language: null,
                Publisher: null,
                Description: null,
                [.. ReadStringArray(item, "subject").Take(5)],
                CoverUrl(coverId, "L"),
                CoverUrl(coverId, "M"),
                Rating: null,
                CatalogUri.TryParseHttp($"{BaseUrl}/works/{workId}"),
                "Open Library"));
        }

        return list;
    }

    private static string? ExtractWorkId(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var last = key.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return string.IsNullOrWhiteSpace(last) ? null : last;
    }

    private static Uri? CoverUrl(int? coverId, string size) =>
        coverId is > 0
            ? new Uri(string.Create(CultureInfo.InvariantCulture, $"https://covers.openlibrary.org/b/id/{coverId.Value}-{size}.jpg"), UriKind.Absolute)
            : null;

    private static string SubjectSlug(string genre)
    {
        var cleaned = SlugPattern().Replace(genre.Trim(), "_").Trim('_');
        return string.Create(cleaned.Length, cleaned, static (span, src) =>
        {
            for (var i = 0; i < src.Length; i++)
            {
                span[i] = char.ToLowerInvariant(src[i]);
            }
        });
    }

    private static string? ReadDescription(JsonElement root)
    {
        if (!root.TryGetProperty("description", out var desc))
        {
            return null;
        }

        if (desc.ValueKind == JsonValueKind.String)
        {
            return desc.GetString()?.Trim();
        }

        return desc.ValueKind == JsonValueKind.Object ? ReadString(desc, "value") : null;
    }

    private static int? ReadFirstCoverId(JsonElement root) =>
        root.TryGetProperty("covers", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0 && arr[0].TryGetInt32(out var id)
            ? id
            : null;

    private static string? ReadString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;

    private static int? ReadInt(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static double? ReadDouble(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? n : null;

    private static string[] ReadStringArray(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array
            ? [.. arr.EnumerateArray().Where(static x => x.ValueKind == JsonValueKind.String).Select(static x => x.GetString()?.Trim() ?? string.Empty).Where(static x => x.Length > 0)]
            : [];

    [GeneratedRegex(@"[^a-zA-Z0-9]+", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex SlugPattern();

    private sealed record EditionMeta(
        string[] Authors,
        string? Isbn13,
        string? Isbn10,
        int? Pages,
        string? Publisher,
        string? PublishDate,
        string? Language);
}
