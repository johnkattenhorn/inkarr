using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Downloads;

public sealed class TransmissionDownloadClient(IHttpClientFactory httpClientFactory) : IDownloadClientAdapter
{
    public const string HttpClientName = "transmission";
    private static readonly string[] TorrentFields = ["percentDone", "status", "eta", "downloadDir", "name", "error"];

    public string ClientKind => "transmission";
    public string Protocol => "torrent";

    public async Task<ErrorOr<DownloadClientTestResult>> TestAsync(
        DownloadClientRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var doc = await RpcAsync(config, "session-get", null, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            var version = doc.Value.RootElement.TryGetProperty("arguments", out var args)
                && args.TryGetProperty("version", out var v)
                && v.ValueKind == JsonValueKind.String
                    ? v.GetString() ?? "unknown"
                    : "unknown";
            return new DownloadClientTestResult(ClientKind, $"Connected to Transmission {version}");
        }
    }

    public async Task<ErrorOr<DownloadSubmissionResult>> SubmitAsync(
        DownloadClientRuntimeConfig config,
        Uri downloadUri,
        string releaseTitle,
        CancellationToken cancellationToken)
    {
        var doc = await RpcAsync(config, "torrent-add", new { filename = downloadUri.AbsoluteUri }, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            if (doc.Value.RootElement.TryGetProperty("arguments", out var args))
            {
                var added = args.TryGetProperty("torrent-added", out var a)
                    ? a
                    : args.TryGetProperty("torrent-duplicate", out var d) ? d : default;
                if (added.ValueKind == JsonValueKind.Object
                    && added.TryGetProperty("hashString", out var hash)
                    && hash.ValueKind == JsonValueKind.String)
                {
                    return new DownloadSubmissionResult(ClientKind, hash.GetString()!);
                }
            }

            return Error.Failure("transmission.submit_failed", "Transmission did not return a torrent hash.");
        }
    }

    public async Task<ErrorOr<DownloadStatusResult>> GetStatusAsync(
        DownloadClientRuntimeConfig config,
        string externalRef,
        CancellationToken cancellationToken)
    {
        var doc = await RpcAsync(
            config,
            "torrent-get",
            new
            {
                ids = new[] { externalRef },
                fields = TorrentFields,
            },
            cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            return ParseTorrent(doc.Value.RootElement, config);
        }
    }

    private async Task<ErrorOr<JsonDocument>> RpcAsync(
        DownloadClientRuntimeConfig config,
        string method,
        object? arguments,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress.TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl))
        {
            return Error.Validation("transmission.incomplete", "Transmission URL is required.");
        }

        var url = baseUrl.EndsWith("/transmission/rpc", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/transmission/rpc";
        var payload = JsonSerializer.Serialize(new { method, arguments });
        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var first = CreateRequest(url, payload, config, null);
            using var firstRes = await client.SendAsync(first, cancellationToken);
            if (firstRes.StatusCode == HttpStatusCode.Conflict
                && firstRes.Headers.TryGetValues("X-Transmission-Session-Id", out var sessionIds))
            {
                var sessionId = sessionIds.FirstOrDefault();
                using var retry = CreateRequest(url, payload, config, sessionId);
                using var retryRes = await client.SendAsync(retry, cancellationToken);
                if (!retryRes.IsSuccessStatusCode)
                {
                    return UpstreamError.Transient("transmission.http_error", $"Transmission returned HTTP {(int)retryRes.StatusCode}.");
                }

                return await JsonDocument.ParseAsync(await retryRes.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            }

            if (!firstRes.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("transmission.http_error", $"Transmission returned HTTP {(int)firstRes.StatusCode}.");
            }

            return await JsonDocument.ParseAsync(await firstRes.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("transmission.unreachable", "Unable to reach Transmission.");
        }
    }

    private static HttpRequestMessage CreateRequest(string url, string payload, DownloadClientRuntimeConfig config, string? sessionId)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute))
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrEmpty(sessionId))
        {
            req.Headers.Add("X-Transmission-Session-Id", sessionId);
        }

        if (!string.IsNullOrEmpty(config.Settings.Username) || !string.IsNullOrEmpty(config.Secret))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{config.Settings.Username}:{config.Secret}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
        }

        return req;
    }

    private static DownloadStatusResult ParseTorrent(JsonElement root, DownloadClientRuntimeConfig config)
    {
        if (!root.TryGetProperty("arguments", out var args)
            || !args.TryGetProperty("torrents", out var arr)
            || arr.ValueKind != JsonValueKind.Array
            || arr.GetArrayLength() == 0)
        {
            return new DownloadStatusResult("downloading", 0, null, "waiting_for_queue", null);
        }

        var item = arr[0];
        var err = item.TryGetProperty("error", out var e) && e.TryGetInt32(out var code) ? code : 0;
        if (err > 0)
        {
            return new DownloadStatusResult("failed", 0, null, "transmission_failed", null);
        }

        var pct = item.TryGetProperty("percentDone", out var p) && p.TryGetDouble(out var d) ? Math.Round(d * 100, 1) : 0;
        if (pct >= 99.9)
        {
            var dir = item.TryGetProperty("downloadDir", out var dd) && dd.ValueKind == JsonValueKind.String ? dd.GetString() ?? string.Empty : string.Empty;
            var name = item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? string.Empty : string.Empty;
            var full = string.IsNullOrEmpty(name) ? dir : Path.Combine(dir, name);
            return new DownloadStatusResult("done", 100, null, null, config.Settings.MapPath(full));
        }

        var eta = item.TryGetProperty("eta", out var etaEl) && etaEl.TryGetInt64(out var sec) && sec > 0
            ? TimeSpan.FromSeconds(sec).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
            : null;
        return new DownloadStatusResult("downloading", pct, eta, null, null);
    }
}
