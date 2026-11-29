using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ErrorOr;
using Inkarr.Domain.Books;

namespace Inkarr.Infrastructure.Catalog;

public sealed class HardcoverCatalogClient(IHttpClientFactory httpClientFactory, TimeProvider clock)
{
    public const string HttpClientName = "hardcover";
    private static readonly Uri Endpoint = new("https://api.hardcover.app/v1/graphql", UriKind.Absolute);

    private const string BookFields = """
        id
        title
        subtitle
        slug
        description
        pages
        release_date
        rating
        cached_image
        cached_tags
        contributions(limit: 5) { author { name } }
        book_series(limit: 3) { position series { name } }
        editions(limit: 5) { isbn_13 isbn_10 publisher { name } language { language } }
        """;

    public async Task<ErrorOr<string>> TestTokenAsync(string token, CancellationToken cancellationToken)
    {
        var result = await QueryAsync(token, "query { me { username } }", null, cancellationToken);
        if (result.IsError)
        {
            return result.Errors;
        }

        using var doc = result.Value;
        if (!doc.RootElement.TryGetProperty("me", out var meEl))
        {
            return UpstreamError.AuthExpired("hardcover.invalid_token", "Hardcover rejected the API token.");
        }

        var first = meEl.ValueKind == JsonValueKind.Array && meEl.GetArrayLength() > 0 ? meEl[0] : meEl;
        var username = first.ValueKind == JsonValueKind.Object && first.TryGetProperty("username", out var u)
            ? u.GetString()
            : null;
        return string.IsNullOrWhiteSpace(username) ? "Hardcover user" : username;
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> SearchAsync(string token, string query, int limit, CancellationToken cancellationToken)
    {
        const string gql = """
            query SearchBooks($q: String!, $perPage: Int!) {
              search(query: $q, query_type: "Book", per_page: $perPage) {
                results
              }
            }
            """;

        var result = await QueryAsync(token, gql, new { q = query, perPage = Math.Clamp(limit, 1, 50) }, cancellationToken);
        if (result.IsError)
        {
            return result.Errors;
        }

        using var doc = result.Value;
        return ParseSearchHits(doc.RootElement);
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> GetPopularAsync(string token, int limit, CancellationToken cancellationToken)
    {
        var gql = """
            query PopularBooks($limit: Int!) {
              books(where: {compilation: {_eq: false}}, order_by: {users_count: desc}, limit: $limit) {
                __FIELDS__
              }
            }
            """.Replace("__FIELDS__", BookFields, StringComparison.Ordinal);
        return await QueryBookListAsync(token, gql, new { limit = Math.Clamp(limit, 1, 50) }, cancellationToken);
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> GetNewReleasesAsync(string token, int limit, CancellationToken cancellationToken)
    {
        var today = clock.GetUtcNow().UtcDateTime;
        var cutoff = today.AddDays(-120).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var gql = """
            query NewReleases($cutoff: date!, $today: date!, $limit: Int!) {
              books(
                where: {compilation: {_eq: false}, release_date: {_gte: $cutoff, _lte: $today}}
                order_by: {users_count: desc}
                limit: $limit
              ) {
                __FIELDS__
              }
            }
            """.Replace("__FIELDS__", BookFields, StringComparison.Ordinal);
        return await QueryBookListAsync(token, gql, new { cutoff, today = todayStr, limit = Math.Clamp(limit, 1, 50) }, cancellationToken);
    }

    public async Task<ErrorOr<CatalogBook>> GetBookAsync(string token, int bookId, CancellationToken cancellationToken)
    {
        var gql = """
            query BookById($id: Int!) {
              books(where: {id: {_eq: $id}}, limit: 1) {
                __FIELDS__
              }
            }
            """.Replace("__FIELDS__", BookFields, StringComparison.Ordinal);
        var books = await QueryBookListAsync(token, gql, new { id = bookId }, cancellationToken);
        if (books.IsError)
        {
            return books.Errors;
        }

        return books.Value.Count > 0
            ? books.Value[0]
            : Error.NotFound("book.not_found", "Book not found on Hardcover.");
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> GetWantToReadAsync(
        string token,
        int limit,
        CancellationToken cancellationToken)
    {
        var gql = """
            query WantToRead($limit: Int!) {
              me {
                user_books(where: {status_id: {_eq: 1}}, order_by: {updated_at: desc}, limit: $limit) {
                  book {
                    __FIELDS__
                  }
                }
              }
            }
            """.Replace("__FIELDS__", BookFields, StringComparison.Ordinal);

        var result = await QueryAsync(token, gql, new { limit = Math.Clamp(limit, 1, 200) }, cancellationToken);
        if (result.IsError)
        {
            return result.Errors;
        }

        using var doc = result.Value;
        var list = new List<CatalogBook>();
        if (!doc.RootElement.TryGetProperty("me", out var meEl))
        {
            return list;
        }

        var meObj = meEl.ValueKind == JsonValueKind.Array && meEl.GetArrayLength() > 0 ? meEl[0] : meEl;
        if (meObj.ValueKind != JsonValueKind.Object
            || !meObj.TryGetProperty("user_books", out var userBooks)
            || userBooks.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var entry in userBooks.EnumerateArray())
        {
            if (entry.TryGetProperty("book", out var bookEl) && bookEl.ValueKind == JsonValueKind.Object)
            {
                var parsed = MapBookNode(bookEl);
                if (parsed is not null)
                {
                    list.Add(parsed);
                }
            }
        }

        return list;
    }

    public async Task<ErrorOr<IReadOnlyList<CatalogBook>>> ListByAsync(
        string token,
        string kind,
        string name,
        int limit,
        CancellationToken cancellationToken)
    {
        var capped = Math.Clamp(limit, 1, 50);
        if (string.Equals(kind, "author", StringComparison.OrdinalIgnoreCase))
        {
            var gql = """
                query ByAuthor($name: String!, $limit: Int!) {
                  books(
                    where: {compilation: {_eq: false}, contributions: {author: {name: {_ilike: $name}}}}
                    order_by: {users_count: desc}
                    limit: $limit
                  ) { __FIELDS__ }
                }
                """.Replace("__FIELDS__", BookFields, StringComparison.Ordinal);
            return await QueryBookListAsync(token, gql, new { name = $"%{name}%", limit = capped }, cancellationToken);
        }

        if (string.Equals(kind, "series", StringComparison.OrdinalIgnoreCase))
        {
            var gql = """
                query BySeries($name: String!, $limit: Int!) {
                  books(
                    where: {compilation: {_eq: false}, book_series: {series: {name: {_ilike: $name}}}}
                    order_by: {users_count: desc}
                    limit: $limit
                  ) { __FIELDS__ }
                }
                """.Replace("__FIELDS__", BookFields, StringComparison.Ordinal);
            return await QueryBookListAsync(token, gql, new { name = $"%{name}%", limit = capped }, cancellationToken);
        }

        return await SearchAsync(token, name, capped, cancellationToken);
    }

    private async Task<ErrorOr<IReadOnlyList<CatalogBook>>> QueryBookListAsync(
        string token,
        string gql,
        object variables,
        CancellationToken cancellationToken)
    {
        var result = await QueryAsync(token, gql, variables, cancellationToken);
        if (result.IsError)
        {
            return result.Errors;
        }

        using var doc = result.Value;
        if (!doc.RootElement.TryGetProperty("books", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<CatalogBook>();
        }

        var list = new List<CatalogBook>();
        foreach (var item in arr.EnumerateArray())
        {
            var mapped = MapBookNode(item);
            if (mapped is not null)
            {
                list.Add(mapped);
            }
        }

        return list;
    }

    private async Task<ErrorOr<JsonDocument>> QueryAsync(
        string token,
        string query,
        object? variables,
        CancellationToken cancellationToken)
    {
        var cleanToken = token.Trim();
        if (cleanToken.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            cleanToken = cleanToken[7..].Trim();
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cleanToken);
        req.Headers.UserAgent.ParseAdd("Inkarr/0.1");
        req.Content = JsonContent.Create(new { query, variables });

        var client = httpClientFactory.CreateClient(HttpClientName);
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(req, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("hardcover.unreachable", "Unable to reach Hardcover API.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("hardcover.timeout", "Hardcover API request timed out.");
        }

        using (response)
        {
            return await ParseGraphQlResponseAsync(response, cancellationToken);
        }
    }

    private static async Task<ErrorOr<JsonDocument>> ParseGraphQlResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return UpstreamError.AuthExpired("hardcover.auth_failed", "Hardcover API token was rejected.");
        }

        if (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
        {
            return UpstreamError.Transient("hardcover.transient", "Hardcover API is temporarily unavailable.");
        }

        if (!response.IsSuccessStatusCode)
        {
            return UpstreamError.Permanent("hardcover.http_error", "Hardcover API returned an unexpected error.");
        }

        using var rawDoc = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        if (rawDoc.RootElement.TryGetProperty("errors", out var errs) && errs.GetArrayLength() > 0)
        {
            var msg = errs[0].TryGetProperty("message", out var m) ? m.GetString() ?? "GraphQL error" : "GraphQL error";
            return msg.Contains("auth", StringComparison.OrdinalIgnoreCase) || msg.Contains("jwt", StringComparison.OrdinalIgnoreCase)
                ? UpstreamError.AuthExpired("hardcover.auth_failed", msg)
                : UpstreamError.Permanent("hardcover.graphql_error", msg);
        }

        return rawDoc.RootElement.TryGetProperty("data", out var data)
            ? JsonDocument.Parse(data.GetRawText())
            : UpstreamError.Permanent("hardcover.bad_payload", "Hardcover returned no data.");
    }

    private static List<CatalogBook> ParseSearchHits(JsonElement data)
    {
        if (!data.TryGetProperty("search", out var search)
            || !search.TryGetProperty("results", out var results)
            || !results.TryGetProperty("hits", out var hits)
            || hits.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<CatalogBook>();
        foreach (var hit in hits.EnumerateArray())
        {
            if (hit.TryGetProperty("document", out var doc))
            {
                var mapped = MapSearchDocument(doc);
                if (mapped is not null)
                {
                    list.Add(mapped);
                }
            }
        }

        return list;
    }

    private static CatalogBook? MapSearchDocument(JsonElement doc)
    {
        var id = ReadStringOrNumber(doc, "id");
        var title = ReadString(doc, "title");
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title) || !BookRef.TryFrom($"hc:{id}", out var bookRef))
        {
            return null;
        }

        var authors = ReadStringArray(doc, "author_names");
        var genres = ReadStringArray(doc, "genres").Take(5).ToArray();
        var isbns = ReadStringArray(doc, "isbns");
        var isbn13 = isbns.FirstOrDefault(static x => x.Length == 13);
        var isbn10 = isbns.FirstOrDefault(static x => x.Length == 10);
        var cover = doc.TryGetProperty("image", out var img) && img.ValueKind == JsonValueKind.Object
            ? CatalogUri.TryParseHttp(ReadString(img, "url"))
            : null;
        var slug = ReadString(doc, "slug");
        var release = ReadString(doc, "release_date") ?? ReadStringOrNumber(doc, "release_year");

        return new CatalogBook(
            bookRef,
            title,
            ReadString(doc, "subtitle"),
            authors,
            ParseSearchSeries(doc),
            isbn13,
            isbn10,
            ReadInt(doc, "pages"),
            release,
            Language: null,
            Publisher: null,
            ReadString(doc, "description"),
            genres,
            cover,
            cover,
            ReadDouble(doc, "rating"),
            string.IsNullOrEmpty(slug) ? null : CatalogUri.TryParseHttp($"https://hardcover.app/books/{slug}"),
            "Hardcover");
    }

    private static CatalogBook? MapBookNode(JsonElement node)
    {
        var id = ReadStringOrNumber(node, "id");
        var title = ReadString(node, "title");
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title) || !BookRef.TryFrom($"hc:{id}", out var bookRef))
        {
            return null;
        }

        var (isbn13, isbn10, publisher, language) = ParseEditions(node);
        var cover = node.TryGetProperty("cached_image", out var img) && img.ValueKind == JsonValueKind.Object
            ? CatalogUri.TryParseHttp(ReadString(img, "url"))
            : null;
        var slug = ReadString(node, "slug");

        return new CatalogBook(
            bookRef,
            title,
            ReadString(node, "subtitle"),
            ParseAuthors(node),
            ParseNodeSeries(node),
            isbn13,
            isbn10,
            ReadInt(node, "pages"),
            ReadString(node, "release_date"),
            language,
            publisher,
            ReadString(node, "description"),
            ParseCachedGenres(node),
            cover,
            cover,
            ReadDouble(node, "rating"),
            string.IsNullOrEmpty(slug) ? null : CatalogUri.TryParseHttp($"https://hardcover.app/books/{slug}"),
            "Hardcover");
    }

    private static string[] ParseAuthors(JsonElement node)
    {
        if (!node.TryGetProperty("contributions", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return
        [
            .. arr.EnumerateArray()
                .Select(static c => c.TryGetProperty("author", out var a) && a.ValueKind == JsonValueKind.Object ? ReadString(a, "name") : null)
                .Where(static n => !string.IsNullOrWhiteSpace(n))
                .Select(static n => n!) // filtered non-null above
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    private static BookSeriesEntry[] ParseNodeSeries(JsonElement node)
    {
        if (!node.TryGetProperty("book_series", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<BookSeriesEntry>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.TryGetProperty("series", out var s) && s.ValueKind == JsonValueKind.Object)
            {
                var name = ReadString(s, "name");
                if (!string.IsNullOrEmpty(name))
                {
                    list.Add(new BookSeriesEntry(name, ReadStringOrNumber(item, "position")));
                }
            }
        }

        return [.. list];
    }

    private static BookSeriesEntry[] ParseSearchSeries(JsonElement doc)
    {
        if (doc.TryGetProperty("featured_series", out var fs) && fs.ValueKind == JsonValueKind.Object)
        {
            var sName = fs.TryGetProperty("series", out var s) && s.ValueKind == JsonValueKind.Object
                ? ReadString(s, "name")
                : null;
            if (!string.IsNullOrEmpty(sName))
            {
                return [new BookSeriesEntry(sName, ReadStringOrNumber(fs, "position"))];
            }
        }

        return [.. ReadStringArray(doc, "series_names").Select(static n => new BookSeriesEntry(n, Sequence: null))];
    }

    private static (string? Isbn13, string? Isbn10, string? Publisher, string? Language) ParseEditions(JsonElement node)
    {
        if (!node.TryGetProperty("editions", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return (null, null, null, null);
        }

        string? isbn13 = null;
        string? isbn10 = null;
        string? publisher = null;
        string? language = null;
        foreach (var ed in arr.EnumerateArray())
        {
            isbn13 ??= ReadString(ed, "isbn_13");
            isbn10 ??= ReadString(ed, "isbn_10");
            if (publisher is null && ed.TryGetProperty("publisher", out var p) && p.ValueKind == JsonValueKind.Object)
            {
                publisher = ReadString(p, "name");
            }

            if (language is null && ed.TryGetProperty("language", out var l) && l.ValueKind == JsonValueKind.Object)
            {
                language = ReadString(l, "language");
            }
        }

        return (isbn13, isbn10, publisher, language);
    }

    private static string[] ParseCachedGenres(JsonElement node)
    {
        if (!node.TryGetProperty("cached_tags", out var tags) || tags.ValueKind != JsonValueKind.Object
            || !tags.TryGetProperty("Genre", out var genres) || genres.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return
        [
            .. genres.EnumerateArray()
                .Select(static g => g.ValueKind == JsonValueKind.Object ? ReadString(g, "tag") : null)
                .Where(static t => !string.IsNullOrWhiteSpace(t))
                .Select(static t => t!) // filtered non-null above
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(5),
        ];
    }

    private static string? ReadString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()?.Trim()
            : null;

    private static string? ReadStringOrNumber(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()?.Trim(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        };
    }

    private static int? ReadInt(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)
            ? n
            : null;

    private static double? ReadDouble(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n)
            ? n
            : null;

    private static string[] ReadStringArray(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return
        [
            .. arr.EnumerateArray()
                .Where(static x => x.ValueKind == JsonValueKind.String)
                .Select(static x => x.GetString()?.Trim() ?? string.Empty)
                .Where(static x => x.Length > 0),
        ];
    }
}
