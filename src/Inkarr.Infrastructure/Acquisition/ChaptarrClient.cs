using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Scoring;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Acquisition;

public sealed class ChaptarrClient(IHttpClientFactory httpClientFactory) : IChaptarrClient
{
    public const string HttpClientName = "chaptarr";

    public async Task<ErrorOr<ChaptarrTestResult>> TestConnectionAsync(
        string serverAddress,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var baseUrl = serverAddress.Trim().TrimEnd('/');
        var statusDoc = await ApiAsync(baseUrl, apiKey, HttpMethod.Get, "/system/status", null, cancellationToken);
        if (statusDoc.IsError)
        {
            return statusDoc.Errors;
        }

        string version;
        using (statusDoc.Value)
        {
            var appName = ReadString(statusDoc.Value.RootElement, "appName") ?? string.Empty;
            if (!appName.Contains("chaptarr", StringComparison.OrdinalIgnoreCase)
                && !appName.Contains("readarr", StringComparison.OrdinalIgnoreCase))
            {
                return Error.Validation("chaptarr.not_chaptarr", "Server does not appear to be Chaptarr.");
            }

            version = ReadString(statusDoc.Value.RootElement, "version") ?? string.Empty;
        }

        var folders = await FetchRootFoldersAsync(baseUrl, apiKey, cancellationToken);
        var quality = await FetchProfilesAsync(baseUrl, apiKey, "/qualityprofile", cancellationToken);
        var metadata = await FetchProfilesAsync(baseUrl, apiKey, "/metadataprofile", cancellationToken);
        return new ChaptarrTestResult(version, folders, quality, metadata);
    }

    public async Task<ErrorOr<ChaptarrHandoffResult>> SendBookAsync(
        ChaptarrRuntimeConfig config,
        BookRef bookRef,
        string title,
        string primaryAuthor,
        string? isbn13,
        CancellationToken cancellationToken)
    {
        var s = config.Settings;
        if (string.IsNullOrEmpty(s.RootFolderPath) || s.QualityProfileId is null || s.MetadataProfileId is null)
        {
            return Error.Validation("chaptarr.incomplete", "Select a Chaptarr eBook root folder and profiles in Settings first.");
        }

        var candidate = await FindCandidateAsync(s.ServerAddress, config.ApiKey, bookRef, title, primaryAuthor, isbn13, cancellationToken);
        if (candidate.IsError)
        {
            return candidate.Errors;
        }

        using (candidate.Value)
        {
            var candEl = candidate.Value.RootElement;
            var candTitle = ReadString(candEl, "title") ?? title;
            var bookId = await EnsureBookAddedAsync(s.ServerAddress, config.ApiKey, s, candEl, cancellationToken);
            if (bookId.IsError)
            {
                return bookId.Errors;
            }

            var search = await TriggerSearchAsync(config, bookId.Value, cancellationToken);
            if (search.IsError)
            {
                return search.Errors;
            }

            return new ChaptarrHandoffResult(bookId.Value, candTitle);
        }
    }

    public async Task<ErrorOr<ChaptarrQueueStatus>> GetStatusAsync(
        ChaptarrRuntimeConfig config,
        int chaptarrBookId,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress;
        var idStr = chaptarrBookId.ToString(CultureInfo.InvariantCulture);

        var filesDoc = await ApiAsync(baseUrl, config.ApiKey, HttpMethod.Get, $"/bookfile?bookId={idStr}", null, cancellationToken);
        if (!filesDoc.IsError)
        {
            using (filesDoc.Value)
            {
                var imported = FindFirstFilePath(filesDoc.Value.RootElement);
                if (!string.IsNullOrEmpty(imported))
                {
                    return new ChaptarrQueueStatus("done", 100, null, null, config.Settings.MapPath(imported));
                }
            }
        }

        var queueDoc = await ApiAsync(baseUrl, config.ApiKey, HttpMethod.Get, "/queue?pageSize=200&includeUnknownAuthorItems=false", null, cancellationToken);
        if (queueDoc.IsError)
        {
            return queueDoc.Errors;
        }

        using (queueDoc.Value)
        {
            return ParseQueueEntry(queueDoc.Value.RootElement, chaptarrBookId);
        }
    }

    public async Task<ErrorOr<Success>> TriggerSearchAsync(
        ChaptarrRuntimeConfig config,
        int chaptarrBookId,
        CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new { name = "BookSearch", bookIds = new[] { chaptarrBookId } });
        var result = await ApiAsync(config.Settings.ServerAddress, config.ApiKey, HttpMethod.Post, "/command", body, cancellationToken);
        if (result.IsError)
        {
            return result.Errors;
        }

        result.Value.Dispose();
        return Result.Success;
    }

    private async Task<ErrorOr<JsonDocument>> FindCandidateAsync(
        string baseUrl,
        string apiKey,
        BookRef bookRef,
        string title,
        string primaryAuthor,
        string? isbn13,
        CancellationToken cancellationToken)
    {
        var terms = new List<string>();
        if (bookRef.Value.StartsWith("hc:", StringComparison.Ordinal))
        {
            terms.Add(bookRef.Value);
        }

        if (!string.IsNullOrWhiteSpace(isbn13))
        {
            terms.Add($"isbn:{isbn13.Trim()}");
        }

        terms.Add($"{title} {primaryAuthor}".Trim());
        terms.Add(title.Trim());

        foreach (var term in terms.Distinct(StringComparer.Ordinal))
        {
            var doc = await ApiAsync(baseUrl, apiKey, HttpMethod.Get, $"/book/lookup?term={Uri.EscapeDataString(term)}", null, cancellationToken);
            if (doc.IsError)
            {
                return doc.Errors;
            }

            using (doc.Value)
            {
                if (doc.Value.RootElement.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var directLookup = term.StartsWith("hc:", StringComparison.Ordinal) || term.StartsWith("isbn:", StringComparison.Ordinal);
                var best = PickBestCandidate(doc.Value.RootElement, title, primaryAuthor, directLookup);
                if (best is not null)
                {
                    return JsonDocument.Parse(best.Value.GetRawText());
                }
            }
        }

        return Error.NotFound("chaptarr.no_match", "Book could not be matched in Chaptarr.");
    }

    private async Task<ErrorOr<int>> EnsureBookAddedAsync(
        string baseUrl,
        string apiKey,
        Domain.Settings.ChaptarrSettings s,
        JsonElement candidate,
        CancellationToken cancellationToken)
    {
        var localId = ReadInt(candidate, "localBookId");
        if (localId is > 0)
        {
            var monitorBody = JsonSerializer.Serialize(new { bookIds = new[] { localId.Value }, monitored = true });
            var mon = await ApiAsync(baseUrl, apiKey, HttpMethod.Put, "/book/monitor", monitorBody, cancellationToken);
            if (!mon.IsError)
            {
                mon.Value.Dispose();
            }

            return localId.Value;
        }

        var node = JsonNode.Parse(candidate.GetRawText())?.AsObject();
        if (node is null)
        {
            return UpstreamError.Permanent("chaptarr.bad_candidate", "Chaptarr returned an unreadable book object.");
        }

        node["monitored"] = true;
        node["ebookMonitored"] = true;
        node["audiobookMonitored"] = false;
        node["mediaType"] = "ebook";
        node["addOptions"] = new JsonObject { ["addType"] = "manual", ["searchForNewBook"] = false };

        var author = node["author"] as JsonObject ?? [];
        author["qualityProfileId"] = s.QualityProfileId;
        author["metadataProfileId"] = s.MetadataProfileId;
        author["rootFolderPath"] = s.RootFolderPath;
        author["monitored"] = false;
        author["monitorNewItems"] = "none";
        author["addOptions"] = new JsonObject { ["monitor"] = "none", ["searchForMissingBooks"] = false };
        node["author"] = author;

        var added = await ApiAsync(baseUrl, apiKey, HttpMethod.Post, "/book", node.ToJsonString(), cancellationToken);
        if (added.IsError)
        {
            return added.Errors;
        }

        using (added.Value)
        {
            var newId = ReadInt(added.Value.RootElement, "id");
            return newId is > 0
                ? newId.Value
                : UpstreamError.Permanent("chaptarr.add_failed", "Chaptarr did not return a book ID after adding.");
        }
    }

    private async Task<IReadOnlyList<ChaptarrRootFolder>> FetchRootFoldersAsync(
        string baseUrl,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var doc = await ApiAsync(baseUrl, apiKey, HttpMethod.Get, "/rootfolder", null, cancellationToken);
        if (doc.IsError)
        {
            return [];
        }

        using (doc.Value)
        {
            if (doc.Value.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var all = new List<ChaptarrRootFolder>();
            foreach (var f in doc.Value.RootElement.EnumerateArray())
            {
                var path = ReadString(f, "path");
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                var isAudioOnly = ReadInt(f, "folderType") == 1 && ReadInt(f, "ebookQualityProfileId") is null;
                if (isAudioOnly)
                {
                    continue;
                }

                all.Add(new ChaptarrRootFolder(
                    path,
                    ReadString(f, "name") ?? path,
                    ReadInt(f, "ebookQualityProfileId") ?? ReadInt(f, "defaultQualityProfileId"),
                    ReadInt(f, "ebookMetadataProfileId") ?? ReadInt(f, "defaultMetadataProfileId")));
            }

            return all;
        }
    }

    private async Task<IReadOnlyList<ChaptarrOptionItem>> FetchProfilesAsync(
        string baseUrl,
        string apiKey,
        string path,
        CancellationToken cancellationToken)
    {
        var doc = await ApiAsync(baseUrl, apiKey, HttpMethod.Get, path, null, cancellationToken);
        if (doc.IsError)
        {
            return [];
        }

        using (doc.Value)
        {
            if (doc.Value.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var items = new List<ChaptarrOptionItem>();
            foreach (var p in doc.Value.RootElement.EnumerateArray())
            {
                var id = ReadInt(p, "id");
                var name = ReadString(p, "name");
                if (id is null || string.IsNullOrEmpty(name))
                {
                    continue;
                }

                var isAudio = string.Equals(ReadString(p, "profileType"), "audiobook", StringComparison.OrdinalIgnoreCase)
                    || ReadInt(p, "profileType") == 1;
                if (!isAudio)
                {
                    items.Add(new ChaptarrOptionItem(id.Value, name));
                }
            }

            return items;
        }
    }

    private async Task<ErrorOr<JsonDocument>> ApiAsync(
        string baseUrl,
        string apiKey,
        HttpMethod method,
        string path,
        string? jsonBody,
        CancellationToken cancellationToken)
    {
        using var req = new HttpRequestMessage(method, new Uri($"{baseUrl}/api/v1{path}", UriKind.Absolute));
        req.Headers.Add("X-Api-Key", apiKey);
        req.Headers.Accept.ParseAdd("application/json");
        if (jsonBody is not null)
        {
            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(req, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("chaptarr.unreachable", "Unable to reach Chaptarr.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("chaptarr.timeout", "Chaptarr request timed out.");
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return UpstreamError.AuthExpired("chaptarr.bad_key", "Chaptarr rejected the API key.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("chaptarr.http_error", string.Create(
                    CultureInfo.InvariantCulture,
                    $"Chaptarr returned HTTP {(int)response.StatusCode}."));
            }

            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            return string.IsNullOrWhiteSpace(text) ? JsonDocument.Parse("{}") : JsonDocument.Parse(text);
        }
    }

    private static JsonElement? PickBestCandidate(JsonElement array, string title, string primaryAuthor, bool directLookup)
    {
        if (directLookup && array.GetArrayLength() > 0)
        {
            return array[0];
        }

        var wantWords = ReleaseScorer.Normalize(title).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var authorLast = ReleaseScorer.Normalize(primaryAuthor).Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        JsonElement? best = null;
        var bestScore = 0.0;

        foreach (var cand in array.EnumerateArray())
        {
            var candTitle = ReadString(cand, "title") ?? string.Empty;
            var candAuthor = cand.TryGetProperty("author", out var a) && a.ValueKind == JsonValueKind.Object
                ? ReleaseScorer.Normalize(ReadString(a, "authorName") ?? string.Empty)
                : string.Empty;
            if (!string.IsNullOrEmpty(authorLast) && !candAuthor.Split(' ').Contains(authorLast, StringComparer.Ordinal))
            {
                continue;
            }

            var haveWords = ReleaseScorer.Normalize(candTitle).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (wantWords.Length == 0 || haveWords.Length == 0)
            {
                continue;
            }

            var hit = (double)wantWords.Count(w => haveWords.Contains(w, StringComparer.Ordinal)) / wantWords.Length;
            if (hit < 0.75)
            {
                continue;
            }

            var extra = (double)haveWords.Count(w => !wantWords.Contains(w, StringComparer.Ordinal)) / haveWords.Length;
            var score = hit - (extra * 0.5);
            if (score > bestScore)
            {
                bestScore = score;
                best = cand;
            }
        }

        return best;
    }

    private static string? FindFirstFilePath(JsonElement arr)
    {
        if (arr.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var item in arr.EnumerateArray())
        {
            var path = ReadString(item, "path");
            if (!string.IsNullOrEmpty(path))
            {
                return path;
            }
        }

        return null;
    }

    private static ChaptarrQueueStatus ParseQueueEntry(JsonElement root, int chaptarrBookId)
    {
        if (!root.TryGetProperty("records", out var records) || records.ValueKind != JsonValueKind.Array)
        {
            return new ChaptarrQueueStatus("downloading", 0, null, "chaptarr_waiting", null);
        }

        foreach (var rec in records.EnumerateArray())
        {
            if (ReadInt(rec, "bookId") != chaptarrBookId)
            {
                continue;
            }

            var size = ReadDouble(rec, "size") ?? 0;
            var left = ReadDouble(rec, "sizeleft") ?? 0;
            var pct = size > 0 ? Math.Round((size - left) / size * 100.0, 1) : 0;
            var eta = ReadString(rec, "timeleft");
            var err = ReadString(rec, "errorMessage");
            return new ChaptarrQueueStatus("downloading", pct, eta, err, null);
        }

        return new ChaptarrQueueStatus("downloading", 0, null, "chaptarr_waiting", null);
    }

    private static string? ReadString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;

    private static int? ReadInt(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static double? ReadDouble(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n) ? n : null;
}
