using System.Net.Http.Headers;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Library;

public sealed class AudiobookshelfLibraryClient(IHttpClientFactory httpClientFactory) : ILibraryAdapter
{
    public const string HttpClientName = "audiobookshelf";

    public string ProviderName => "Audiobookshelf";
    public string SuccessSummary => "Connected to Audiobookshelf.";

    public async Task<ErrorOr<IReadOnlyList<LibraryItem>>> FetchItemsAsync(
        LibraryRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress;
        var publicUrl = string.IsNullOrEmpty(config.Settings.PublicAddress) ? baseUrl : config.Settings.PublicAddress;
        if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(config.ApiKey))
        {
            return Array.Empty<LibraryItem>();
        }

        var libId = await ResolveLibraryIdAsync(baseUrl, config.ApiKey, config.Settings.LibraryId, cancellationToken);
        if (libId.IsError)
        {
            return libId.Errors;
        }

        var url = $"{baseUrl}/api/libraries/{Uri.EscapeDataString(libId.Value)}/items?limit=0&minified=1";
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Absolute));
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("abs.http_error", "Audiobookshelf returned an error.");
            }

            using var doc = await JsonDocument.ParseAsync(
                await res.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            return ParseItems(doc.RootElement, publicUrl);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("abs.unreachable", "Unable to reach Audiobookshelf.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("abs.timeout", "Audiobookshelf request timed out.");
        }
    }

    public async Task TriggerScanAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(config.Settings.ServerAddress) || string.IsNullOrEmpty(config.ApiKey))
        {
            return;
        }

        var libId = await ResolveLibraryIdAsync(config.Settings.ServerAddress, config.ApiKey, config.Settings.LibraryId, cancellationToken);
        if (libId.IsError)
        {
            return;
        }

        var url = $"{config.Settings.ServerAddress}/api/libraries/{Uri.EscapeDataString(libId.Value)}/scan?force=1";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute));
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var _ = await client.SendAsync(req, cancellationToken);
        }
        catch (HttpRequestException)
        {
            // Scan trigger is best-effort.
        }
    }

    private async Task<ErrorOr<string>> ResolveLibraryIdAsync(
        string baseUrl,
        string apiKey,
        string configuredId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(configuredId))
        {
            return configuredId;
        }

        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri($"{baseUrl}/api/libraries", UriKind.Absolute));
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("abs.libraries_failed", "Could not list Audiobookshelf libraries.");
            }

            using var doc = await JsonDocument.ParseAsync(
                await res.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            if (doc.RootElement.TryGetProperty("libraries", out var libs) && libs.ValueKind == JsonValueKind.Array)
            {
                foreach (var lib in libs.EnumerateArray())
                {
                    if (string.Equals(ReadString(lib, "mediaType"), "book", StringComparison.OrdinalIgnoreCase))
                    {
                        var id = ReadString(lib, "id");
                        if (!string.IsNullOrEmpty(id))
                        {
                            return id;
                        }
                    }
                }
            }

            return Error.NotFound("abs.no_book_library", "No book library found in Audiobookshelf.");
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("abs.unreachable", "Unable to reach Audiobookshelf.");
        }
    }

    private static List<LibraryItem> ParseItems(JsonElement root, string publicUrl)
    {
        if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<LibraryItem>();
        foreach (var item in results.EnumerateArray())
        {
            var id = ReadString(item, "id");
            if (string.IsNullOrEmpty(id)
                || !item.TryGetProperty("media", out var media)
                || !media.TryGetProperty("metadata", out var meta))
            {
                continue;
            }

            var title = ReadString(meta, "title");
            if (string.IsNullOrEmpty(title))
            {
                continue;
            }

            var author = ReadString(meta, "authorName") ?? string.Empty;
            var isbn = ReadString(meta, "isbn");
            var path = ReadString(item, "path");
            var link = string.IsNullOrEmpty(publicUrl) ? null : $"{publicUrl}/item/{id}";
            list.Add(new LibraryItem(id, title, author, isbn, path, link));
        }

        return list;
    }

    private static string? ReadString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;
}
