using System.Globalization;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Downloads;

public sealed class SabnzbdDownloadClient(IHttpClientFactory httpClientFactory) : IDownloadClientAdapter
{
    public const string HttpClientName = "sabnzbd";

    public string ClientKind => "sabnzbd";
    public string Protocol => "usenet";

    public async Task<ErrorOr<DownloadClientTestResult>> TestAsync(
        DownloadClientRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var doc = await ApiAsync(config, "version", string.Empty, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            var version = ReadString(doc.Value.RootElement, "version") ?? "unknown";
            return new DownloadClientTestResult(ClientKind, $"Connected to SABnzbd v{version}");
        }
    }

    public async Task<ErrorOr<DownloadSubmissionResult>> SubmitAsync(
        DownloadClientRuntimeConfig config,
        Uri downloadUri,
        string releaseTitle,
        CancellationToken cancellationToken)
    {
        var extra = $"&name={Uri.EscapeDataString(downloadUri.AbsoluteUri)}&nzbname={Uri.EscapeDataString(releaseTitle)}&cat={Uri.EscapeDataString(config.Settings.Category)}";
        var doc = await ApiAsync(config, "addurl", extra, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            var root = doc.Value.RootElement;
            if (root.TryGetProperty("nzo_ids", out var ids) && ids.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in ids.EnumerateArray())
                {
                    var nzoId = el.GetString();
                    if (!string.IsNullOrWhiteSpace(nzoId))
                    {
                        return new DownloadSubmissionResult(ClientKind, nzoId);
                    }
                }
            }

            return Error.Failure("sabnzbd.submit_failed", ReadString(root, "error") ?? "SABnzbd did not return a job ID.");
        }
    }

    public async Task<ErrorOr<DownloadStatusResult>> GetStatusAsync(
        DownloadClientRuntimeConfig config,
        string externalRef,
        CancellationToken cancellationToken)
    {
        var queueDoc = await ApiAsync(config, "queue", string.Empty, cancellationToken);
        if (!queueDoc.IsError)
        {
            using (queueDoc.Value)
            {
                var found = FindQueueSlot(queueDoc.Value.RootElement, externalRef);
                if (found is not null)
                {
                    return found;
                }
            }
        }

        var histDoc = await ApiAsync(config, "history", "&limit=50", cancellationToken);
        if (histDoc.IsError)
        {
            return histDoc.Errors;
        }

        using (histDoc.Value)
        {
            return FindHistorySlot(histDoc.Value.RootElement, externalRef, config);
        }
    }

    private async Task<ErrorOr<JsonDocument>> ApiAsync(
        DownloadClientRuntimeConfig config,
        string mode,
        string extraQuery,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress.TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(config.Secret))
        {
            return Error.Validation("sabnzbd.incomplete", "SABnzbd URL and API key are required.");
        }

        var url = $"{baseUrl}/api?mode={mode}&apikey={Uri.EscapeDataString(config.Secret)}&output=json{extraQuery}";
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Absolute));
        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("sabnzbd.http_error", $"SABnzbd returned HTTP {(int)res.StatusCode}.");
            }

            return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("sabnzbd.unreachable", "Unable to reach SABnzbd.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("sabnzbd.timeout", "SABnzbd request timed out.");
        }
    }

    private static DownloadStatusResult? FindQueueSlot(JsonElement root, string nzoId)
    {
        if (!root.TryGetProperty("queue", out var queue)
            || !queue.TryGetProperty("slots", out var slots)
            || slots.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var slot in slots.EnumerateArray())
        {
            if (!string.Equals(ReadString(slot, "nzo_id"), nzoId, StringComparison.Ordinal))
            {
                continue;
            }

            var pct = double.TryParse(ReadString(slot, "percentage"), CultureInfo.InvariantCulture, out var p) ? p : 0;
            var eta = ReadString(slot, "timeleft");
            return new DownloadStatusResult("downloading", pct, eta, null, null);
        }

        return null;
    }

    private static DownloadStatusResult FindHistorySlot(JsonElement root, string nzoId, DownloadClientRuntimeConfig config)
    {
        if (!root.TryGetProperty("history", out var hist)
            || !hist.TryGetProperty("slots", out var slots)
            || slots.ValueKind != JsonValueKind.Array)
        {
            return new DownloadStatusResult("downloading", 0, null, "waiting_for_queue", null);
        }

        foreach (var slot in slots.EnumerateArray())
        {
            if (!string.Equals(ReadString(slot, "nzo_id"), nzoId, StringComparison.Ordinal))
            {
                continue;
            }

            var status = ReadString(slot, "status") ?? string.Empty;
            if (string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase))
            {
                var storage = ReadString(slot, "storage") ?? string.Empty;
                return new DownloadStatusResult("done", 100, null, null, config.Settings.MapPath(storage));
            }

            if (string.Equals(status, "Failed", StringComparison.OrdinalIgnoreCase))
            {
                return new DownloadStatusResult("failed", 0, null, "sabnzbd_failed", null);
            }
        }

        return new DownloadStatusResult("downloading", 0, null, "waiting_for_queue", null);
    }

    private static string? ReadString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
}
