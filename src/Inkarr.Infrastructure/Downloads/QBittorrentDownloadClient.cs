using System.Globalization;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Downloads;

public sealed class QBittorrentDownloadClient(IHttpClientFactory httpClientFactory) : IDownloadClientAdapter
{
    public const string HttpClientName = "qbittorrent";

    public string ClientKind => "qbittorrent";
    public string Protocol => "torrent";

    public async Task<ErrorOr<DownloadClientTestResult>> TestAsync(
        DownloadClientRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var cookie = await LoginAsync(config, cancellationToken);
        if (cookie.IsError)
        {
            return cookie.Errors;
        }

        var url = $"{config.Settings.ServerAddress.TrimEnd('/')}/api/v2/app/version";
        using var req = CreateRequest(HttpMethod.Get, url, cookie.Value);
        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("qbittorrent.http_error", $"qBittorrent returned HTTP {(int)res.StatusCode}.");
            }

            var version = (await res.Content.ReadAsStringAsync(cancellationToken)).Trim();
            return new DownloadClientTestResult(ClientKind, $"Connected to qBittorrent {version}");
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("qbittorrent.unreachable", "Unable to reach qBittorrent.");
        }
    }

    public async Task<ErrorOr<DownloadSubmissionResult>> SubmitAsync(
        DownloadClientRuntimeConfig config,
        Uri downloadUri,
        string releaseTitle,
        CancellationToken cancellationToken)
    {
        var cookie = await LoginAsync(config, cancellationToken);
        if (cookie.IsError)
        {
            return cookie.Errors;
        }

        var tag = $"inkarr-{Guid.NewGuid():N}"[..18];
        var url = $"{config.Settings.ServerAddress.TrimEnd('/')}/api/v2/torrents/add";
        using var req = CreateRequest(HttpMethod.Post, url, cookie.Value);
        req.Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["urls"] = downloadUri.AbsoluteUri,
            ["category"] = config.Settings.Category,
            ["tags"] = tag,
        });

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("qbittorrent.add_failed", $"qBittorrent returned HTTP {(int)res.StatusCode}.");
            }

            return new DownloadSubmissionResult(ClientKind, tag);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("qbittorrent.unreachable", "Unable to reach qBittorrent.");
        }
    }

    public async Task<ErrorOr<DownloadStatusResult>> GetStatusAsync(
        DownloadClientRuntimeConfig config,
        string externalRef,
        CancellationToken cancellationToken)
    {
        var cookie = await LoginAsync(config, cancellationToken);
        if (cookie.IsError)
        {
            return cookie.Errors;
        }

        var url = $"{config.Settings.ServerAddress.TrimEnd('/')}/api/v2/torrents/info?tag={Uri.EscapeDataString(externalRef)}";
        using var req = CreateRequest(HttpMethod.Get, url, cookie.Value);
        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("qbittorrent.http_error", $"qBittorrent returned HTTP {(int)res.StatusCode}.");
            }

            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return ParseTorrent(doc.RootElement, config);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("qbittorrent.unreachable", "Unable to reach qBittorrent.");
        }
    }

    private async Task<ErrorOr<string?>> LoginAsync(DownloadClientRuntimeConfig config, CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress.TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl))
        {
            return Error.Validation("qbittorrent.incomplete", "qBittorrent URL is required.");
        }

        if (string.IsNullOrEmpty(config.Settings.Username) && string.IsNullOrEmpty(config.Secret))
        {
            return (string?)null;
        }

        var url = $"{baseUrl}/api/v2/auth/login";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["username"] = config.Settings.Username,
                ["password"] = config.Secret,
            }),
        };

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            var body = (await res.Content.ReadAsStringAsync(cancellationToken)).Trim();
            if (!res.IsSuccessStatusCode || !string.Equals(body, "Ok.", StringComparison.OrdinalIgnoreCase))
            {
                return Error.Validation("qbittorrent.auth_failed", "qBittorrent rejected credentials.");
            }

            if (res.Headers.TryGetValues("Set-Cookie", out var cookies))
            {
                var sid = cookies.FirstOrDefault(static c => c.StartsWith("SID=", StringComparison.OrdinalIgnoreCase));
                return sid?.Split(';', 2)[0];
            }

            return (string?)null;
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("qbittorrent.unreachable", "Unable to reach qBittorrent.");
        }
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string url, string? cookie)
    {
        var req = new HttpRequestMessage(method, new Uri(url, UriKind.Absolute));
        if (!string.IsNullOrEmpty(cookie))
        {
            req.Headers.Add("Cookie", cookie);
        }

        return req;
    }

    private static DownloadStatusResult ParseTorrent(JsonElement root, DownloadClientRuntimeConfig config)
    {
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
        {
            return new DownloadStatusResult("downloading", 0, null, "waiting_for_queue", null);
        }

        var item = root[0];
        var progress = item.TryGetProperty("progress", out var p) && p.TryGetDouble(out var d) ? Math.Round(d * 100, 1) : 0;
        var state = item.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() ?? string.Empty : string.Empty;
        var contentPath = item.TryGetProperty("content_path", out var cp) && cp.ValueKind == JsonValueKind.String
            ? cp.GetString()
            : item.TryGetProperty("save_path", out var sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() : null;

        if (progress >= 99.9 || state.Contains("UP", StringComparison.OrdinalIgnoreCase))
        {
            return new DownloadStatusResult("done", 100, null, null, contentPath is null ? null : config.Settings.MapPath(contentPath));
        }

        if (state.Contains("error", StringComparison.OrdinalIgnoreCase) || state.Contains("missing", StringComparison.OrdinalIgnoreCase))
        {
            return new DownloadStatusResult("failed", progress, null, "qbittorrent_failed", null);
        }

        var etaSec = item.TryGetProperty("eta", out var e) && e.TryGetInt64(out var sec) && sec is > 0 and < 8_640_000
            ? TimeSpan.FromSeconds(sec).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
            : null;
        var stalled = state.Contains("stalledDL", StringComparison.OrdinalIgnoreCase);
        return new DownloadStatusResult(stalled ? "stalled" : "downloading", progress, etaSec, stalled ? "download_stalled" : null, null);
    }
}
