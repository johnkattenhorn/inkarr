using System.Globalization;
using System.Text.Json;
using ErrorOr;
using Inkarr.Domain.Books;

namespace Inkarr.Infrastructure.Catalog;

public sealed class GoogleBooksCatalogClient(IHttpClientFactory httpClientFactory)
{
    public const string HttpClientName = "googlebooks";
    private const string BaseUrl = "https://www.googleapis.com/books/v1/volumes";

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> SearchAsync(
        string query,
        string? apiKey,
        int limit,
        CancellationToken cancellationToken)
    {
        var capped = Math.Clamp(limit, 1, 40);
        var url = $"{BaseUrl}?q={Uri.EscapeDataString(query.Trim())}&maxResults={capped.ToString(CultureInfo.InvariantCulture)}";
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            url += $"&key={Uri.EscapeDataString(apiKey.Trim())}";
        }

        var doc = await GetJsonAsync(new Uri(url, UriKind.Absolute), cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            if (!doc.Value.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<CatalogBook>();
            }

            var list = new List<CatalogBook>();
            foreach (var item in items.EnumerateArray())
            {
                var mapped = MapVolume(item);
                if (mapped is not null)
                {
                    list.Add(mapped);
                }
            }

            return list;
        }
    }

    public async Task<ErrorOr<CatalogBook>> GetBookAsync(string volumeId, string? apiKey, CancellationToken cancellationToken)
    {
        var url = $"{BaseUrl}/{Uri.EscapeDataString(volumeId.Trim())}";
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            url += $"?key={Uri.EscapeDataString(apiKey.Trim())}";
        }

        var doc = await GetJsonAsync(new Uri(url, UriKind.Absolute), cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            var mapped = MapVolume(doc.Value.RootElement);
            return mapped is not null
                ? mapped
                : Error.NotFound("book.not_found", "Book not found on Google Books.");
        }
    }

    private async Task<ErrorOr<JsonDocument>> GetJsonAsync(Uri uri, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var response = await client.GetAsync(uri, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return Error.NotFound("book.not_found", "Book not found on Google Books.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("googlebooks.http_error", "Google Books API returned an error.");
            }

            return await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("googlebooks.unreachable", "Unable to reach Google Books API.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("googlebooks.timeout", "Google Books request timed out.");
        }
    }

    private static CatalogBook? MapVolume(JsonElement item)
    {
        var id = ReadString(item, "id");
        if (string.IsNullOrEmpty(id) || !BookRef.TryFrom($"gb:{id}", out var bookRef)
            || !item.TryGetProperty("volumeInfo", out var info) || info.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var title = ReadString(info, "title");
        if (string.IsNullOrEmpty(title))
        {
            return null;
        }

        var (isbn13, isbn10) = ParseIsbns(info);
        var thumb = info.TryGetProperty("imageLinks", out var links) && links.ValueKind == JsonValueKind.Object
            ? CatalogUri.TryParseHttp((ReadString(links, "thumbnail") ?? ReadString(links, "smallThumbnail"))?.Replace("http://", "https://", StringComparison.OrdinalIgnoreCase))
            : null;

        return new CatalogBook(
            bookRef,
            title,
            ReadString(info, "subtitle"),
            ReadStringArray(info, "authors"),
            [],
            isbn13,
            isbn10,
            ReadInt(info, "pageCount"),
            ReadString(info, "publishedDate"),
            ReadString(info, "language"),
            ReadString(info, "publisher"),
            ReadString(info, "description"),
            [.. ReadStringArray(info, "categories").Take(5)],
            thumb,
            thumb,
            ReadDouble(info, "averageRating"),
            CatalogUri.TryParseHttp(ReadString(info, "infoLink")),
            "Google Books");
    }

    private static (string? Isbn13, string? Isbn10) ParseIsbns(JsonElement info)
    {
        if (!info.TryGetProperty("industryIdentifiers", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return (null, null);
        }

        string? isbn13 = null;
        string? isbn10 = null;
        foreach (var entry in arr.EnumerateArray())
        {
            var type = ReadString(entry, "type");
            var val = ReadString(entry, "identifier");
            if (string.Equals(type, "ISBN_13", StringComparison.OrdinalIgnoreCase))
            {
                isbn13 ??= val;
            }
            else if (string.Equals(type, "ISBN_10", StringComparison.OrdinalIgnoreCase))
            {
                isbn10 ??= val;
            }
        }

        return (isbn13, isbn10);
    }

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
}
