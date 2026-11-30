using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;
using Microsoft.Extensions.Caching.Memory;

namespace Inkarr.Infrastructure.Library;

public sealed class KavitaLibraryClient(
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache) : ILibraryAdapter
{
    public const string HttpClientName = "kavita";
    private const int KavitaBookLibraryType = 2;
    private const int KavitaLightNovelLibraryType = 4;

    public string ProviderName => "Kavita";
    public string SuccessSummary => "Connected to Kavita.";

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

        var libraryId = await ResolveLibraryIdAsync(baseUrl, config.ApiKey, config.Settings.LibraryId, cancellationToken);
        if (libraryId.IsError)
        {
            return libraryId.Errors;
        }

        var payload = string.IsNullOrEmpty(libraryId.Value)
            ? "{}"
            : JsonSerializer.Serialize(new
            {
                statements = new[] { new { comparison = 0, field = 19, value = libraryId.Value } },
                combination = 0,
                limitTo = 0,
            });

        var response = await SendAuthenticatedAsync(
            baseUrl,
            config.ApiKey,
            () =>
            {
                var req = new HttpRequestMessage(
                    HttpMethod.Post,
                    new Uri($"{baseUrl}/api/Series/all-v2?pageNumber=1&pageSize=1000", UriKind.Absolute))
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json"),
                };
                return req;
            },
            cancellationToken);

        if (response.IsError)
        {
            return response.Errors;
        }

        using var res = response.Value;
        if (!res.IsSuccessStatusCode)
        {
            return UpstreamError.Transient("kavita.http_error", "Kavita returned an error while listing series.");
        }

        try
        {
            using var doc = await JsonDocument.ParseAsync(
                await res.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            return ParseSeries(doc.RootElement, publicUrl, libraryId.Value);
        }
        catch (JsonException)
        {
            return UpstreamError.Transient("kavita.invalid_json", "Kavita returned an unreadable response.");
        }
    }

    public async Task TriggerScanAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(config.Settings.ServerAddress) || string.IsNullOrEmpty(config.ApiKey))
        {
            return;
        }

        var libraryId = await ResolveLibraryIdAsync(
            config.Settings.ServerAddress,
            config.ApiKey,
            config.Settings.LibraryId,
            cancellationToken);
        if (libraryId.IsError || string.IsNullOrEmpty(libraryId.Value))
        {
            return;
        }

        var url = $"{config.Settings.ServerAddress}/api/Library/scan?libraryId={Uri.EscapeDataString(libraryId.Value)}&force=false";
        var response = await SendAuthenticatedAsync(
            config.Settings.ServerAddress,
            config.ApiKey,
            () => new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute)),
            cancellationToken);

        if (!response.IsError)
        {
            response.Value.Dispose();
        }
    }

    private async Task<ErrorOr<string>> ResolveLibraryIdAsync(
        string baseUrl,
        string apiKey,
        string configuredId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(configuredId))
        {
            return configuredId.Trim();
        }

        var response = await SendAuthenticatedAsync(
            baseUrl,
            apiKey,
            () => new HttpRequestMessage(HttpMethod.Get, new Uri($"{baseUrl}/api/Library/libraries", UriKind.Absolute)),
            cancellationToken);

        if (response.IsError)
        {
            return response.Errors;
        }

        using var res = response.Value;
        if (!res.IsSuccessStatusCode)
        {
            return UpstreamError.Transient("kavita.libraries_failed", "Could not list Kavita libraries.");
        }

        try
        {
            using var doc = await JsonDocument.ParseAsync(
                await res.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);

            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return string.Empty;
            }

            string? fallbackId = null;
            foreach (var lib in doc.RootElement.EnumerateArray())
            {
                var id = ReadId(lib, "id");
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                fallbackId ??= id;
                if (lib.TryGetProperty("type", out var typeEl)
                    && typeEl.ValueKind == JsonValueKind.Number
                    && typeEl.TryGetInt32(out var typeNum)
                    && typeNum is KavitaBookLibraryType or KavitaLightNovelLibraryType)
                {
                    return id;
                }
            }

            return fallbackId ?? string.Empty;
        }
        catch (JsonException)
        {
            return UpstreamError.Transient("kavita.invalid_json", "Kavita returned an unreadable library list.");
        }
    }

    private async Task<ErrorOr<HttpResponseMessage>> SendAuthenticatedAsync(
        string baseUrl,
        string apiKey,
        Func<HttpRequestMessage> requestFactory,
        CancellationToken cancellationToken)
    {
        var tokenResult = await GetTokenAsync(baseUrl, apiKey, forceRefresh: false, cancellationToken);
        if (tokenResult.IsError)
        {
            return tokenResult.Errors;
        }

        var first = await SendWithBearerAsync(requestFactory, tokenResult.Value, cancellationToken);
        if (first.IsError)
        {
            return first.Errors;
        }

        if (first.Value.StatusCode != HttpStatusCode.Unauthorized)
        {
            return first;
        }

        first.Value.Dispose();
        var refreshed = await GetTokenAsync(baseUrl, apiKey, forceRefresh: true, cancellationToken);
        if (refreshed.IsError)
        {
            return refreshed.Errors;
        }

        return await SendWithBearerAsync(requestFactory, refreshed.Value, cancellationToken);
    }

    private async Task<ErrorOr<HttpResponseMessage>> SendWithBearerAsync(
        Func<HttpRequestMessage> requestFactory,
        string jwtToken,
        CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        using var req = requestFactory();
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwtToken);
        try
        {
            return await client.SendAsync(req, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("kavita.unreachable", "Unable to reach Kavita.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("kavita.timeout", "Kavita request timed out.");
        }
    }

    private async Task<ErrorOr<string>> GetTokenAsync(
        string baseUrl,
        string apiKey,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        var cacheKey = BuildTokenCacheKey(baseUrl, apiKey);
        if (!forceRefresh && cache.TryGetValue(cacheKey, out string? cached) && !string.IsNullOrEmpty(cached))
        {
            return cached;
        }

        cache.Remove(cacheKey);

        var url = $"{baseUrl}/api/Plugin/authenticate?apiKey={Uri.EscapeDataString(apiKey)}&pluginName=Inkarr";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute));
        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Error.Validation("kavita.auth_failed", "Kavita rejected the API key.");
            }

            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("kavita.auth_error", "Kavita authentication failed.");
            }

            using var doc = await JsonDocument.ParseAsync(
                await res.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var token = ReadString(doc.RootElement, "token");
            if (string.IsNullOrEmpty(token))
            {
                return UpstreamError.Transient("kavita.missing_token", "Kavita did not return an authentication token.");
            }

            cache.Set(cacheKey, token, TimeSpan.FromMinutes(10));
            return token;
        }
        catch (JsonException)
        {
            return UpstreamError.Transient("kavita.invalid_json", "Kavita authentication returned invalid JSON.");
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("kavita.unreachable", "Unable to reach Kavita.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("kavita.timeout", "Kavita authentication timed out.");
        }
    }

    private static string BuildTokenCacheKey(string baseUrl, string apiKey)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey)));
        return $"kavita:jwt:{baseUrl}:{hash}";
    }

    private static List<LibraryItem> ParseSeries(JsonElement root, string publicUrl, string defaultLibraryId)
    {
        var arr = root.ValueKind == JsonValueKind.Array
            ? root
            : root.TryGetProperty("result", out var resultEl) && resultEl.ValueKind == JsonValueKind.Array
                ? resultEl
                : default;

        if (arr.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<LibraryItem>();
        foreach (var el in arr.EnumerateArray())
        {
            var id = ReadId(el, "id");
            var title = ReadString(el, "name") ?? ReadString(el, "originalName");
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title))
            {
                continue;
            }

            var libId = ReadId(el, "libraryId") ?? defaultLibraryId;
            var author = ReadAuthor(el);
            var isbn = ReadString(el, "isbn") ?? ReadNestedString(el, "metadata", "isbn");
            var path = ReadString(el, "folderPath");
            var link = string.IsNullOrEmpty(publicUrl)
                ? null
                : !string.IsNullOrEmpty(libId)
                    ? $"{publicUrl}/library/{Uri.EscapeDataString(libId)}/series/{Uri.EscapeDataString(id)}"
                    : $"{publicUrl}/series/{Uri.EscapeDataString(id)}";

            list.Add(new LibraryItem(id, title, author, isbn, path, link));
        }

        return list;
    }

    private static string ReadAuthor(JsonElement el)
    {
        var direct = ReadString(el, "author") ?? ReadString(el, "authorName");
        if (!string.IsNullOrEmpty(direct))
        {
            return direct;
        }

        if (el.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object)
        {
            var fromWriters = ReadFirstPersonName(meta, "writers") ?? ReadFirstPersonName(meta, "authors");
            if (!string.IsNullOrEmpty(fromWriters))
            {
                return fromWriters;
            }
        }

        return ReadFirstPersonName(el, "writers") ?? ReadFirstPersonName(el, "authors") ?? string.Empty;
    }

    private static string? ReadFirstPersonName(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var item in arr.EnumerateArray())
        {
            var name = item.ValueKind == JsonValueKind.String
                ? item.GetString()?.Trim()
                : ReadString(item, "name");
            if (!string.IsNullOrEmpty(name))
            {
                return name;
            }
        }

        return null;
    }

    private static string? ReadNestedString(JsonElement el, string outer, string inner) =>
        el.TryGetProperty(outer, out var obj) && obj.ValueKind == JsonValueKind.Object
            ? ReadString(obj, inner)
            : null;

    private static string? ReadId(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()?.Trim(),
            JsonValueKind.Number => v.GetInt64().ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private static string? ReadString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;
}
