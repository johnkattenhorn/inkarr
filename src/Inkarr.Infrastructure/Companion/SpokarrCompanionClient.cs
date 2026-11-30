using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Infrastructure.Catalog;
using Microsoft.Extensions.Caching.Memory;

namespace Inkarr.Infrastructure.Companion;

public sealed class SpokarrCompanionClient(
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache) : ISpokarrCompanionClient
{
    public const string HttpClientName = "spokarr";

    private static readonly TimeSpan LookupCacheDuration = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, string> _sessions = new(StringComparer.Ordinal);

    public async Task<ErrorOr<SpokarrTestResult>> TestAsync(
        SpokarrRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var validation = ValidateConfig(config);
        if (validation.IsError)
        {
            return validation.Errors;
        }

        var version = await ReadHealthVersionAsync(config.ServerAddress, cancellationToken);
        if (version.IsError)
        {
            return version.Errors;
        }

        var login = await LoginAsync(config, cancellationToken);
        if (login.IsError)
        {
            return login.Errors;
        }

        _sessions[SessionKey(config)] = login.Value.Cookie;
        return new SpokarrTestResult(version.Value, login.Value.Username, login.Value.Role);
    }

    public async Task<ErrorOr<AudiobookCandidate?>> LookupAsync(
        SpokarrRuntimeConfig config,
        string title,
        string primaryAuthor,
        CancellationToken cancellationToken)
    {
        var validation = ValidateConfig(config);
        if (validation.IsError)
        {
            return validation.Errors;
        }

        var cacheKey = LookupCacheKey(config.ServerAddress, title, primaryAuthor);
        if (cache.TryGetValue(cacheKey, out CachedLookup? cached) && cached is not null)
        {
            return cached.Candidate;
        }

        var query = string.IsNullOrWhiteSpace(primaryAuthor)
            ? title.Trim()
            : $"{title.Trim()} {primaryAuthor.Trim()}";
        var path = $"/api/search?q={Uri.EscapeDataString(query)}&limit=20";

        var json = await SendAuthenticatedAsync(config, HttpMethod.Get, path, null, cancellationToken);
        if (json.IsError)
        {
            return json.Errors;
        }

        using (json.Value)
        {
            var candidates = ParseSearchCandidates(json.Value.RootElement);
            var best = AudiobookMatcher.PickBestMatch(title, primaryAuthor, candidates);
            cache.Set(cacheKey, new CachedLookup(best), LookupCacheDuration);
            return best;
        }
    }

    public async Task<ErrorOr<SpokarrRequestResult>> RequestAudiobookAsync(
        SpokarrRuntimeConfig config,
        string asin,
        string? title,
        string? primaryAuthor,
        CancellationToken cancellationToken)
    {
        var validation = ValidateConfig(config);
        if (validation.IsError)
        {
            return validation.Errors;
        }

        var cleanAsin = asin.Trim().ToUpperInvariant();
        if (cleanAsin.Length != 10 || !cleanAsin.All(char.IsLetterOrDigit))
        {
            return Error.Validation("spokarr.invalid_asin", "Audiobook ASIN must be 10 alphanumeric characters.");
        }

        var payload = JsonSerializer.Serialize(new { asin = cleanAsin });
        var json = await SendAuthenticatedAsync(config, HttpMethod.Post, "/api/requests", payload, cancellationToken);
        if (json.IsError)
        {
            if (string.Equals(json.FirstError.Code, "spokarr.conflict", StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(title))
            {
                cache.Remove(LookupCacheKey(config.ServerAddress, title, primaryAuthor ?? string.Empty));
            }

            return json.Errors;
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            cache.Remove(LookupCacheKey(config.ServerAddress, title, primaryAuthor ?? string.Empty));
        }

        using (json.Value)
        {
            var root = json.Value.RootElement;
            var id = ReadString(root, "id") ?? string.Empty;
            var status = ReadString(root, "status") ?? "pending";
            return new SpokarrRequestResult(id, cleanAsin, status);
        }
    }

    private async Task<ErrorOr<JsonDocument>> SendAuthenticatedAsync(
        SpokarrRuntimeConfig config,
        HttpMethod method,
        string relativePath,
        string? jsonBody,
        CancellationToken cancellationToken)
    {
        var session = await EnsureSessionCookieAsync(config, forceRefresh: false, cancellationToken);
        if (session.IsError)
        {
            return session.Errors;
        }

        var attempt = await SendOnceAsync(config.ServerAddress, method, relativePath, session.Value, jsonBody, cancellationToken);
        if (!attempt.IsError || !string.Equals(attempt.FirstError.Code, "spokarr.unauthorized", StringComparison.Ordinal))
        {
            return attempt;
        }

        var refreshed = await EnsureSessionCookieAsync(config, forceRefresh: true, cancellationToken);
        if (refreshed.IsError)
        {
            return refreshed.Errors;
        }

        return await SendOnceAsync(config.ServerAddress, method, relativePath, refreshed.Value, jsonBody, cancellationToken);
    }

    private async Task<ErrorOr<string>> EnsureSessionCookieAsync(
        SpokarrRuntimeConfig config,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        var key = SessionKey(config);
        if (!forceRefresh && _sessions.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var login = await LoginAsync(config, cancellationToken);
        if (login.IsError)
        {
            return login.Errors;
        }

        _sessions[key] = login.Value.Cookie;
        return login.Value.Cookie;
    }

    private async Task<ErrorOr<string>> ReadHealthVersionAsync(string serverAddress, CancellationToken cancellationToken)
    {
        var url = $"{serverAddress.TrimEnd('/')}/api/health";
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Absolute));
        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("spokarr.health_failed", $"Spokarr health check returned HTTP {(int)res.StatusCode}.");
            }

            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return ReadString(doc.RootElement, "version") ?? "unknown";
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("spokarr.unreachable", "Unable to reach Spokarr.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("spokarr.timeout", "Spokarr request timed out.");
        }
        catch (JsonException)
        {
            return UpstreamError.Transient("spokarr.invalid_response", "Spokarr returned an unexpected non-JSON response.");
        }
    }

    private async Task<ErrorOr<LoginResult>> LoginAsync(SpokarrRuntimeConfig config, CancellationToken cancellationToken)
    {
        var url = $"{config.ServerAddress.TrimEnd('/')}/api/auth/login";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute));
        req.Content = new StringContent(
            JsonSerializer.Serialize(new { username = config.Username, password = config.Password }),
            Encoding.UTF8,
            "application/json");

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
            {
                return Error.Validation("spokarr.auth_failed", "Spokarr rejected the configured username or password.");
            }

            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("spokarr.login_failed", $"Spokarr login returned HTTP {(int)res.StatusCode}.");
            }

            var cookie = ExtractSessionCookie(res);
            if (string.IsNullOrEmpty(cookie))
            {
                return UpstreamError.Transient("spokarr.no_cookie", "Spokarr login succeeded but did not issue a session cookie.");
            }

            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var userEl = doc.RootElement.TryGetProperty("user", out var u) ? u : default;
            var username = userEl.ValueKind == JsonValueKind.Object ? ReadString(userEl, "username") ?? config.Username : config.Username;
            var role = userEl.ValueKind == JsonValueKind.Object ? ReadString(userEl, "role") ?? "user" : "user";
            return new LoginResult(cookie, username, role);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("spokarr.unreachable", "Unable to reach Spokarr.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("spokarr.timeout", "Spokarr login timed out.");
        }
        catch (JsonException)
        {
            return UpstreamError.Transient("spokarr.invalid_response", "Spokarr login returned an unexpected non-JSON response.");
        }
    }

    private async Task<ErrorOr<JsonDocument>> SendOnceAsync(
        string serverAddress,
        HttpMethod method,
        string relativePath,
        string cookie,
        string? jsonBody,
        CancellationToken cancellationToken)
    {
        var url = $"{serverAddress.TrimEnd('/')}{relativePath}";
        using var req = new HttpRequestMessage(method, new Uri(url, UriKind.Absolute));
        req.Headers.Add("Cookie", cookie);
        if (jsonBody is not null)
        {
            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (res.StatusCode == HttpStatusCode.Unauthorized)
            {
                return Error.Unauthorized("spokarr.unauthorized", "Spokarr session expired.");
            }

            if (!res.IsSuccessStatusCode)
            {
                return await MapErrorResponseAsync(res, cancellationToken);
            }

            return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("spokarr.unreachable", "Unable to reach Spokarr.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("spokarr.timeout", "Spokarr request timed out.");
        }
        catch (JsonException)
        {
            return UpstreamError.Transient("spokarr.invalid_response", "Spokarr returned an unexpected non-JSON response.");
        }
    }

    private static async Task<Error> MapErrorResponseAsync(HttpResponseMessage res, CancellationToken cancellationToken)
    {
        var raw = await res.Content.ReadAsStringAsync(cancellationToken);
        var message = $"Spokarr returned HTTP {(int)res.StatusCode}.";
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                using var errDoc = JsonDocument.Parse(raw);
                var errMsg = ReadString(errDoc.RootElement, "error") ?? ReadString(errDoc.RootElement, "message");
                if (!string.IsNullOrWhiteSpace(errMsg))
                {
                    message = errMsg;
                }
            }
            catch (JsonException)
            {
                // Ignore non-JSON error payloads.
            }
        }

        return res.StatusCode == HttpStatusCode.Conflict
            ? Error.Conflict("spokarr.conflict", message)
            : (int)res.StatusCode >= 500
                ? UpstreamError.Transient("spokarr.http_error", message)
                : Error.Validation("spokarr.request_rejected", message);
    }

    private static List<AudiobookCandidate> ParseSearchCandidates(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<AudiobookCandidate>();
        foreach (var el in root.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var asin = ReadString(el, "asin");
            var title = ReadString(el, "title");
            if (string.IsNullOrWhiteSpace(asin) || string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var statusEl = el.TryGetProperty("status", out var st) && st.ValueKind == JsonValueKind.Object ? st : default;
            var statusState = statusEl.ValueKind == JsonValueKind.Object ? ReadString(statusEl, "state") : null;
            var absId = statusEl.ValueKind == JsonValueKind.Object ? ReadString(statusEl, "absId") : null;
            double? progress = statusEl.ValueKind == JsonValueKind.Object
                && statusEl.TryGetProperty("progress", out var pr)
                && pr.TryGetDouble(out var pVal)
                    ? pVal
                    : null;

            var minutes = el.TryGetProperty("minutes", out var m) && m.TryGetInt32(out var minVal) ? minVal : 0;
            var abridged = el.TryGetProperty("abridged", out var ab) && ab.ValueKind == JsonValueKind.True;
            var cover = ReadString(el, "coverSmall") ?? ReadString(el, "cover");

            list.Add(new AudiobookCandidate(
                asin,
                title,
                ReadStringArray(el, "authors"),
                ReadStringArray(el, "narrators"),
                minutes,
                abridged,
                cover,
                statusState,
                absId,
                progress));
        }

        return list;
    }

    private static ErrorOr<Success> ValidateConfig(SpokarrRuntimeConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.ServerAddress)
            || string.IsNullOrWhiteSpace(config.Username)
            || string.IsNullOrWhiteSpace(config.Password))
        {
            return Error.Validation("spokarr.incomplete", "Spokarr URL, username, and password are required.");
        }

        if (!IsHttpUrl(config.ServerAddress.Trim()))
        {
            return Error.Validation("spokarr.invalid_url", "Spokarr server URL must be a valid HTTP(S) address.");
        }

        if (!string.IsNullOrWhiteSpace(config.PublicAddress) && !IsHttpUrl(config.PublicAddress.Trim()))
        {
            return Error.Validation("spokarr.invalid_public_url", "Spokarr public URL must be a valid HTTP(S) address.");
        }

        return Result.Success;
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));

    private static string? ExtractSessionCookie(HttpResponseMessage res)
    {
        if (!res.Headers.TryGetValues("Set-Cookie", out var values))
        {
            return null;
        }

        foreach (var header in values)
        {
            var semi = header.IndexOf(';', StringComparison.Ordinal);
            var pair = semi >= 0 ? header[..semi] : header;
            if (pair.Contains('=', StringComparison.Ordinal))
            {
                return pair.Trim();
            }
        }

        return null;
    }

    private static string SessionKey(SpokarrRuntimeConfig config)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(config.Password)));
        return $"{config.ServerAddress.TrimEnd('/')}|{config.Username}|{hash}";
    }

    private static string LookupCacheKey(string serverAddress, string title, string primaryAuthor) =>
        $"spokarr:lookup:{serverAddress.TrimEnd('/')}:{AudiobookMatcher.NormalizeTitle(title)}:{AudiobookMatcher.ExtractSurname(primaryAuthor)}";

    private static string? ReadString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;

    private static List<string> ReadStringArray(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var items = new List<string>();
        foreach (var item in prop.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var value = item.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    items.Add(value);
                }
            }
        }

        return items;
    }

    private sealed record CachedLookup(AudiobookCandidate? Candidate);

    private sealed record LoginResult(string Cookie, string Username, string Role);
}
