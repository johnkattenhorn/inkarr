using System.Globalization;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Indexers;

public sealed class ProwlarrIndexerClient(IHttpClientFactory httpClientFactory)
{
    public const string HttpClientName = "prowlarr";

    public async Task<ErrorOr<IndexerTestResult>> TestAsync(
        string serverAddress,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var baseUrl = serverAddress.Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(apiKey))
        {
            return Error.Validation("prowlarr.incomplete", "Prowlarr URL and API key are required.");
        }

        var url = $"{baseUrl}/api/v1/system/status";
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Absolute));
        req.Headers.Add("X-Api-Key", apiKey);

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("prowlarr.http_error", $"Prowlarr returned HTTP {(int)res.StatusCode}.");
            }

            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var version = doc.RootElement.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() ?? string.Empty
                : string.Empty;
            return new IndexerTestResult("Prowlarr", $"Connected to Prowlarr v{version}", 0);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("prowlarr.unreachable", "Unable to reach Prowlarr.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("prowlarr.timeout", "Prowlarr request timed out.");
        }
    }

    public async Task<ErrorOr<IReadOnlyList<IndexedRelease>>> SearchAsync(
        string serverAddress,
        string apiKey,
        string categories,
        string query,
        CancellationToken cancellationToken)
    {
        var baseUrl = serverAddress.Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(apiKey))
        {
            return Array.Empty<IndexedRelease>();
        }

        var catParams = string.Concat(
            categories.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(static c => int.TryParse(c, CultureInfo.InvariantCulture, out _))
                .Select(static c => $"&categories={c}"));
        var url = $"{baseUrl}/api/v1/search?query={Uri.EscapeDataString(query)}&type=search{catParams}";

        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Absolute));
        req.Headers.Add("X-Api-Key", apiKey);

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("prowlarr.http_error", $"Prowlarr returned HTTP {(int)res.StatusCode}.");
            }

            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return ParseResults(doc.RootElement);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("prowlarr.unreachable", "Unable to reach Prowlarr.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("prowlarr.timeout", "Prowlarr search timed out.");
        }
    }

    private static List<IndexedRelease> ParseResults(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<IndexedRelease>();
        foreach (var el in root.EnumerateArray())
        {
            var title = ReadString(el, "title");
            var downloadUri = TryParseDownloadUri(ReadString(el, "downloadUrl") ?? ReadString(el, "magnetUrl"));
            if (string.IsNullOrWhiteSpace(title) || downloadUri is null)
            {
                continue;
            }

            var guid = ReadString(el, "guid") ?? downloadUri.AbsoluteUri;
            var indexer = ReadString(el, "indexer") ?? "Prowlarr";
            var protocol = NormalizeProtocol(ReadString(el, "protocol"), downloadUri);
            var infoUri = CatalogUri.TryParseHttp(ReadString(el, "infoUrl"));
            var size = el.TryGetProperty("size", out var s) && s.TryGetInt64(out var bytes) ? bytes : 0;
            int? seeders = el.TryGetProperty("seeders", out var sd) && sd.TryGetInt32(out var sc) ? sc : null;
            DateTimeOffset? pubDate = DateTimeOffset.TryParse(ReadString(el, "publishDate"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt)
                ? dt
                : null;

            list.Add(new IndexedRelease(guid, title, indexer, protocol, downloadUri, infoUri, size, seeders, pubDate));
        }

        return list;
    }

    internal static Uri? TryParseDownloadUri(string? raw)
    {
        if (!string.IsNullOrWhiteSpace(raw)
            && Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var parsed)
            && (string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                || string.Equals(parsed.Scheme, "magnet", StringComparison.OrdinalIgnoreCase)))
        {
            return parsed;
        }

        return null;
    }

    private static string NormalizeProtocol(string? raw, Uri downloadUri)
    {
        if (string.Equals(raw, "usenet", StringComparison.OrdinalIgnoreCase))
        {
            return "usenet";
        }

        if (string.Equals(raw, "torrent", StringComparison.OrdinalIgnoreCase)
            || string.Equals(downloadUri.Scheme, "magnet", StringComparison.OrdinalIgnoreCase))
        {
            return "torrent";
        }

        return "usenet";
    }

    private static string? ReadString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
}
