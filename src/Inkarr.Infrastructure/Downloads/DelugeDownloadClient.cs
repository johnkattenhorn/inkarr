using System.Text;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Downloads;

public sealed class DelugeDownloadClient(IHttpClientFactory httpClientFactory) : IDownloadClientAdapter
{
    public const string HttpClientName = "deluge";
    private static readonly string[] TorrentStatusFields = ["progress", "state", "save_path", "name"];

    public string ClientKind => "deluge";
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

        var doc = await RpcAsync(config, "daemon.info", [], cookie.Value, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            var version = doc.Value.RootElement.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String
                ? r.GetString() ?? "unknown"
                : "unknown";
            return new DownloadClientTestResult(ClientKind, $"Connected to Deluge {version}");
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

        var method = string.Equals(downloadUri.Scheme, "magnet", StringComparison.OrdinalIgnoreCase)
            ? "core.add_torrent_magnet"
            : "core.add_torrent_url";
        var doc = await RpcAsync(config, method, [downloadUri.AbsoluteUri, new { }], cookie.Value, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            if (doc.Value.RootElement.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(r.GetString()))
            {
                return new DownloadSubmissionResult(ClientKind, r.GetString()!);
            }

            return Error.Failure("deluge.submit_failed", "Deluge did not return a torrent ID.");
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

        var doc = await RpcAsync(
            config,
            "core.get_torrent_status",
            [externalRef, TorrentStatusFields],
            cookie.Value,
            cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            if (!doc.Value.RootElement.TryGetProperty("result", out var item) || item.ValueKind != JsonValueKind.Object)
            {
                return new DownloadStatusResult("downloading", 0, null, "waiting_for_queue", null);
            }

            var pct = item.TryGetProperty("progress", out var p) && p.TryGetDouble(out var d) ? Math.Round(d, 1) : 0;
            var state = item.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() ?? string.Empty : string.Empty;
            if (pct >= 99.9 || string.Equals(state, "Seeding", StringComparison.OrdinalIgnoreCase))
            {
                var savePath = item.TryGetProperty("save_path", out var sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() ?? string.Empty : string.Empty;
                var name = item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? string.Empty : string.Empty;
                var full = string.IsNullOrEmpty(name) ? savePath : Path.Combine(savePath, name);
                return new DownloadStatusResult("done", 100, null, null, config.Settings.MapPath(full));
            }

            if (string.Equals(state, "Error", StringComparison.OrdinalIgnoreCase))
            {
                return new DownloadStatusResult("failed", pct, null, "deluge_failed", null);
            }

            return new DownloadStatusResult("downloading", pct, null, null, null);
        }
    }

    private async Task<ErrorOr<string?>> LoginAsync(DownloadClientRuntimeConfig config, CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress.TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl))
        {
            return Error.Validation("deluge.incomplete", "Deluge Web UI URL is required.");
        }

        var url = $"{baseUrl}/json";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute))
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { method = "auth.login", @params = new object[] { config.Secret }, id = 1 }),
                Encoding.UTF8,
                "application/json"),
        };

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("deluge.http_error", $"Deluge returned HTTP {(int)res.StatusCode}.");
            }

            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (!doc.RootElement.TryGetProperty("result", out var ok) || ok.ValueKind != JsonValueKind.True)
            {
                return Error.Validation("deluge.auth_failed", "Deluge rejected the Web UI password.");
            }

            if (res.Headers.TryGetValues("Set-Cookie", out var cookies))
            {
                return cookies.FirstOrDefault()?.Split(';', 2)[0];
            }

            return (string?)null;
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("deluge.unreachable", "Unable to reach Deluge.");
        }
    }

    private async Task<ErrorOr<JsonDocument>> RpcAsync(
        DownloadClientRuntimeConfig config,
        string method,
        object[] parameters,
        string? cookie,
        CancellationToken cancellationToken)
    {
        var url = $"{config.Settings.ServerAddress.TrimEnd('/')}/json";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute))
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { method, @params = parameters, id = 2 }),
                Encoding.UTF8,
                "application/json"),
        };
        if (!string.IsNullOrEmpty(cookie))
        {
            req.Headers.Add("Cookie", cookie);
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("deluge.http_error", $"Deluge returned HTTP {(int)res.StatusCode}.");
            }

            return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("deluge.unreachable", "Unable to reach Deluge.");
        }
    }
}
