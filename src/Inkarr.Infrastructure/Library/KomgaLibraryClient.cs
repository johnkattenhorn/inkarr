using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Library;

public sealed class KomgaLibraryClient(IHttpClientFactory httpClientFactory) : ILibraryAdapter
{
    public const string HttpClientName = "komga";
    private const int PageSize = 500;
    private const int MaxPages = 20;

    public string ProviderName => "Komga";
    public string SuccessSummary => "Connected to Komga.";

    public async Task<ErrorOr<IReadOnlyList<LibraryItem>>> FetchItemsAsync(
        LibraryRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress;
        var publicUrl = string.IsNullOrEmpty(config.Settings.PublicAddress) ? baseUrl : config.Settings.PublicAddress;
        if (string.IsNullOrEmpty(baseUrl))
        {
            return Array.Empty<LibraryItem>();
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        var items = new List<LibraryItem>();

        for (var page = 0; page < MaxPages; page++)
        {
            var pageResult = await FetchPageAsync(client, config, publicUrl, page, cancellationToken);
            if (pageResult.IsError)
            {
                return pageResult.Errors;
            }

            items.AddRange(pageResult.Value.Items);
            if (pageResult.Value.IsLast)
            {
                break;
            }
        }

        return items;
    }

    private static async Task<ErrorOr<(List<LibraryItem> Items, bool IsLast)>> FetchPageAsync(
        HttpClient client,
        LibraryRuntimeConfig config,
        string publicUrl,
        int page,
        CancellationToken cancellationToken)
    {
        var url = BuildBooksUrl(config.Settings.ServerAddress, config.Settings.LibraryId, page);
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Absolute));
        ApplyAuth(req, config.Settings.Username, config.ApiKey);

        HttpResponseMessage res;
        try
        {
            res = await client.SendAsync(req, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("komga.unreachable", "Unable to reach Komga.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("komga.timeout", "Komga request timed out.");
        }

        using (res)
        {
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Error.Validation("komga.auth_failed", "Komga rejected the configured credentials.");
            }

            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("komga.http_error", "Komga returned an error.");
            }

            try
            {
                using var doc = await JsonDocument.ParseAsync(
                    await res.Content.ReadAsStreamAsync(cancellationToken),
                    cancellationToken: cancellationToken);
                var root = doc.RootElement;
                return (ParseBooks(root, publicUrl), IsLastPage(root, page));
            }
            catch (JsonException)
            {
                return UpstreamError.Transient("komga.invalid_json", "Komga returned an unreadable response.");
            }
        }
    }

    public async Task TriggerScanAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress;
        if (string.IsNullOrEmpty(baseUrl))
        {
            return;
        }

        var libraryIds = await ResolveScanLibraryIdsAsync(config, cancellationToken);
        var client = httpClientFactory.CreateClient(HttpClientName);
        foreach (var libId in libraryIds)
        {
            var url = $"{baseUrl}/api/v1/libraries/{Uri.EscapeDataString(libId)}/scan";
            using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute));
            ApplyAuth(req, config.Settings.Username, config.ApiKey);
            try
            {
                using var _ = await client.SendAsync(req, cancellationToken);
            }
            catch (HttpRequestException)
            {
                // Scan trigger is best-effort.
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Scan trigger is best-effort.
            }
        }
    }

    private async Task<IReadOnlyList<string>> ResolveScanLibraryIdsAsync(
        LibraryRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(config.Settings.LibraryId))
        {
            return [config.Settings.LibraryId.Trim()];
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        using var req = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri($"{config.Settings.ServerAddress}/api/v1/libraries", UriKind.Absolute));
        ApplyAuth(req, config.Settings.Username, config.ApiKey);

        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return [];
            }

            using var doc = await JsonDocument.ParseAsync(
                await res.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var ids = new List<string>();
            foreach (var lib in doc.RootElement.EnumerateArray())
            {
                var id = ReadString(lib, "id");
                if (!string.IsNullOrEmpty(id))
                {
                    ids.Add(id);
                }
            }

            return ids;
        }
        catch (HttpRequestException)
        {
            return [];
        }
        catch (JsonException)
        {
            return [];
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return [];
        }
    }

    private static string BuildBooksUrl(string baseUrl, string libraryId, int page)
    {
        var query = string.Create(CultureInfo.InvariantCulture, $"size={PageSize}&page={page}");
        if (!string.IsNullOrWhiteSpace(libraryId))
        {
            query = $"{query}&library_id={Uri.EscapeDataString(libraryId.Trim())}";
        }

        return $"{baseUrl}/api/v1/books?{query}";
    }

    private static void ApplyAuth(HttpRequestMessage req, string username, string secret)
    {
        if (!string.IsNullOrWhiteSpace(username))
        {
            var raw = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{secret}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", raw);
        }
        else if (!string.IsNullOrWhiteSpace(secret))
        {
            req.Headers.TryAddWithoutValidation("X-API-Key", secret);
        }
    }

    private static bool IsLastPage(JsonElement root, int currentPage)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return true;
        }

        if (root.TryGetProperty("last", out var lastEl) && lastEl.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return lastEl.GetBoolean();
        }

        if (root.TryGetProperty("totalPages", out var totalPagesEl)
            && totalPagesEl.ValueKind == JsonValueKind.Number
            && totalPagesEl.TryGetInt32(out var totalPages))
        {
            return currentPage + 1 >= totalPages;
        }

        return true;
    }

    private static List<LibraryItem> ParseBooks(JsonElement root, string publicUrl)
    {
        var arr = root.ValueKind == JsonValueKind.Array
            ? root
            : root.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array
                ? content
                : default;

        if (arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<LibraryItem>();
        foreach (var el in arr.EnumerateArray())
        {
            var id = ReadString(el, "id");
            var meta = el.TryGetProperty("metadata", out var m) && m.ValueKind == JsonValueKind.Object ? m : el;
            var title = ReadString(meta, "title") ?? ReadString(el, "name");
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title))
            {
                continue;
            }

            var author = ReadFirstAuthor(meta);
            var isbn = ReadString(meta, "isbn");
            var filePath = ReadString(el, "url");
            var link = string.IsNullOrEmpty(publicUrl)
                ? null
                : $"{publicUrl}/book/{Uri.EscapeDataString(id)}";
            list.Add(new LibraryItem(id, title, author, isbn, filePath, link));
        }

        return list;
    }

    private static string ReadFirstAuthor(JsonElement meta)
    {
        if (meta.TryGetProperty("authors", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var name = item.ValueKind == JsonValueKind.String
                    ? item.GetString()?.Trim()
                    : ReadString(item, "name");
                if (!string.IsNullOrEmpty(name))
                {
                    return name;
                }
            }
        }

        return string.Empty;
    }

    private static string? ReadString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;
}
