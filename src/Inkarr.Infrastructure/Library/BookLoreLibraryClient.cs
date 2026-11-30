using System.Net.Http.Headers;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Library;

public sealed class BookLoreLibraryClient(IHttpClientFactory httpClientFactory) : ILibraryAdapter
{
    public const string HttpClientName = "booklore";

    public string ProviderName => "BookLore";
    public string SuccessSummary => "Connected to BookLore.";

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

        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri($"{baseUrl}/api/v1/books", UriKind.Absolute));
        if (!string.IsNullOrEmpty(config.ApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("booklore.http_error", "BookLore returned an error.");
            }

            using var doc = await JsonDocument.ParseAsync(
                await res.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            return ParseBooks(doc.RootElement, publicUrl);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("booklore.unreachable", "Unable to reach BookLore.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("booklore.timeout", "BookLore request timed out.");
        }
    }

    public async Task TriggerScanAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(config.Settings.ServerAddress) || string.IsNullOrEmpty(config.Settings.LibraryId))
        {
            return;
        }

        var url = $"{config.Settings.ServerAddress}/api/v1/libraries/{Uri.EscapeDataString(config.Settings.LibraryId)}/refresh";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute));
        if (!string.IsNullOrEmpty(config.ApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var _ = await client.SendAsync(req, cancellationToken);
        }
        catch (HttpRequestException)
        {
            // Scan trigger is best-effort; BookLore also watches its BookDrop/library folders.
        }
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
            var id = el.TryGetProperty("id", out var idEl) ? idEl.ToString() : string.Empty;
            var meta = el.TryGetProperty("metadata", out var m) && m.ValueKind == JsonValueKind.Object ? m : el;
            var title = ReadString(meta, "title") ?? ReadString(el, "fileName") ?? string.Empty;
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title))
            {
                continue;
            }

            var author = ReadFirstAuthor(meta);
            var isbn13 = ReadString(meta, "isbn13") ?? ReadString(meta, "isbn");
            var filePath = ReadString(el, "filePath");
            var link = string.IsNullOrEmpty(publicUrl) ? null : $"{publicUrl}/book/{id}";
            list.Add(new LibraryItem(id, title, author, isbn13, filePath, link));
        }

        return list;
    }

    private static string ReadFirstAuthor(JsonElement meta)
    {
        if (meta.TryGetProperty("authors", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in arr.EnumerateArray())
            {
                var name = a.ValueKind == JsonValueKind.String ? a.GetString() : ReadString(a, "name");
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name.Trim();
                }
            }
        }

        return ReadString(meta, "author") ?? string.Empty;
    }

    private static string? ReadString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;
}
