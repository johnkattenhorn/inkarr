using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Downloads;

public sealed class NzbgetDownloadClient(IHttpClientFactory httpClientFactory) : IDownloadClientAdapter
{
    public const string HttpClientName = "nzbget";

    public string ClientKind => "nzbget";
    public string Protocol => "usenet";

    public async Task<ErrorOr<DownloadClientTestResult>> TestAsync(
        DownloadClientRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var doc = await RpcAsync(config, "version", [], cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            var version = doc.Value.RootElement.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String
                ? r.GetString() ?? "unknown"
                : "unknown";
            return new DownloadClientTestResult(ClientKind, $"Connected to NZBGet v{version}");
        }
    }

    public async Task<ErrorOr<DownloadSubmissionResult>> SubmitAsync(
        DownloadClientRuntimeConfig config,
        Uri downloadUri,
        string releaseTitle,
        CancellationToken cancellationToken)
    {
        object[] args = [releaseTitle, downloadUri.AbsoluteUri, config.Settings.Category, 0, false, false, string.Empty, 0, "SCORE"];
        var doc = await RpcAsync(config, "append", args, cancellationToken);
        if (doc.IsError)
        {
            return doc.Errors;
        }

        using (doc.Value)
        {
            if (doc.Value.RootElement.TryGetProperty("result", out var r) && r.TryGetInt32(out var id) && id > 0)
            {
                return new DownloadSubmissionResult(ClientKind, id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            return Error.Failure("nzbget.submit_failed", "NZBGet did not accept the NZB.");
        }
    }

    public async Task<ErrorOr<DownloadStatusResult>> GetStatusAsync(
        DownloadClientRuntimeConfig config,
        string externalRef,
        CancellationToken cancellationToken)
    {
        var groups = await RpcAsync(config, "listgroups", [0], cancellationToken);
        if (!groups.IsError)
        {
            using (groups.Value)
            {
                var active = FindGroup(groups.Value.RootElement, externalRef);
                if (active is not null)
                {
                    return active;
                }
            }
        }

        var history = await RpcAsync(config, "history", [false], cancellationToken);
        if (history.IsError)
        {
            return history.Errors;
        }

        using (history.Value)
        {
            return FindHistory(history.Value.RootElement, externalRef, config);
        }
    }

    private async Task<ErrorOr<JsonDocument>> RpcAsync(
        DownloadClientRuntimeConfig config,
        string method,
        object[] parameters,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress.TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl))
        {
            return Error.Validation("nzbget.incomplete", "NZBGet URL is required.");
        }

        var url = $"{baseUrl}/jsonrpc";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute))
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { method, @params = parameters, id = 1 }),
                Encoding.UTF8,
                "application/json"),
        };

        if (!string.IsNullOrEmpty(config.Settings.Username) || !string.IsNullOrEmpty(config.Secret))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{config.Settings.Username}:{config.Secret}"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("nzbget.http_error", $"NZBGet returned HTTP {(int)res.StatusCode}.");
            }

            return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("nzbget.unreachable", "Unable to reach NZBGet.");
        }
    }

    private static DownloadStatusResult? FindGroup(JsonElement root, string externalRef)
    {
        if (!root.TryGetProperty("result", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var el in arr.EnumerateArray())
        {
            if (!el.TryGetProperty("NZBID", out var idEl)
                || !string.Equals(idEl.ToString(), externalRef, StringComparison.Ordinal))
            {
                continue;
            }

            var total = el.TryGetProperty("FileSizeMB", out var t) && t.TryGetDouble(out var tm) ? tm : 0;
            var rem = el.TryGetProperty("RemainingSizeMB", out var r) && r.TryGetDouble(out var rm) ? rm : 0;
            var pct = total > 0 ? Math.Clamp((total - rem) / total * 100, 0, 100) : 0;
            return new DownloadStatusResult("downloading", Math.Round(pct, 1), null, null, null);
        }

        return null;
    }

    private static DownloadStatusResult FindHistory(JsonElement root, string externalRef, DownloadClientRuntimeConfig config)
    {
        if (!root.TryGetProperty("result", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return new DownloadStatusResult("downloading", 0, null, "waiting_for_queue", null);
        }

        foreach (var el in arr.EnumerateArray())
        {
            if (!el.TryGetProperty("NZBID", out var idEl)
                || !string.Equals(idEl.ToString(), externalRef, StringComparison.Ordinal))
            {
                continue;
            }

            var status = el.TryGetProperty("Status", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() ?? string.Empty : string.Empty;
            if (status.StartsWith("SUCCESS", StringComparison.OrdinalIgnoreCase))
            {
                var dest = el.TryGetProperty("DestDir", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? string.Empty : string.Empty;
                return new DownloadStatusResult("done", 100, null, null, config.Settings.MapPath(dest));
            }

            if (status.StartsWith("FAILURE", StringComparison.OrdinalIgnoreCase))
            {
                return new DownloadStatusResult("failed", 0, null, "nzbget_failed", null);
            }
        }

        return new DownloadStatusResult("downloading", 0, null, "waiting_for_queue", null);
    }
}
