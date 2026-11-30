using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Library;

public sealed partial class CalibreWebLibraryClient(IHttpClientFactory httpClientFactory) : ILibraryAdapter
{
    public const string HttpClientName = "calibreweb";
    private const int MaxPages = 20;

    private static readonly XNamespace AtomNs = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace DcNs = "http://purl.org/dc/terms/";
    private static readonly XNamespace DcLegacyNs = "http://purl.org/dc/elements/1.1/";

    public string ProviderName => "CalibreWeb";
    public string SuccessSummary => "Connected to Calibre-Web / CWA.";

    public async Task<ErrorOr<IReadOnlyList<LibraryItem>>> FetchItemsAsync(
        LibraryRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        var baseUrl = config.Settings.ServerAddress;
        var publicUrl = string.IsNullOrEmpty(config.Settings.PublicAddress) ? baseUrl : config.Settings.PublicAddress;
        if (string.IsNullOrEmpty(baseUrl))
        {
            return Array.Empty<LibraryItem>();
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        var items = new List<LibraryItem>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var baseUri = new Uri($"{baseUrl}/", UriKind.Absolute);
        var nextUrl = new Uri(baseUri, "opds/books").ToString();

        for (var page = 0; page < MaxPages && !string.IsNullOrEmpty(nextUrl); page++)
        {
            if (!visited.Add(nextUrl))
            {
                break;
            }

            var pageResult = await FetchPageAsync(client, config, baseUri, nextUrl, publicUrl, cancellationToken);
            if (pageResult.IsError)
            {
                return pageResult.Errors;
            }

            items.AddRange(pageResult.Value.Items);
            nextUrl = pageResult.Value.NextUrl;
        }

        return items;
    }

    public Task TriggerScanAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken) =>
        // Calibre-Web-Automated watches its ingest directory automatically; no scan endpoint is required.
        Task.CompletedTask;

    private static async Task<ErrorOr<(List<LibraryItem> Items, string? NextUrl)>> FetchPageAsync(
        HttpClient client,
        LibraryRuntimeConfig config,
        Uri baseUri,
        string pageUrl,
        string publicUrl,
        CancellationToken cancellationToken)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(pageUrl, UriKind.Absolute));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/atom+xml"));
        ApplyBasicAuth(req, config.Settings.Username, config.ApiKey);

        HttpResponseMessage res;
        try
        {
            res = await client.SendAsync(req, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("calibreweb.unreachable", "Unable to reach Calibre-Web.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("calibreweb.timeout", "Calibre-Web request timed out.");
        }

        using (res)
        {
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Error.Validation("calibreweb.auth_failed", "Calibre-Web rejected the configured credentials.");
            }

            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("calibreweb.http_error", "Calibre-Web OPDS feed returned an error.");
            }

            var xml = await res.Content.ReadAsStringAsync(cancellationToken);
            return ParseFeedPage(xml, baseUri, publicUrl);
        }
    }

    private static ErrorOr<(List<LibraryItem> Items, string? NextUrl)> ParseFeedPage(
        string xml,
        Uri baseUri,
        string publicUrl)
    {
        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            };
            using var stringReader = new StringReader(xml);
            using var xmlReader = XmlReader.Create(stringReader, settings);
            doc = XDocument.Load(xmlReader);
        }
        catch (XmlException)
        {
            return UpstreamError.Transient("calibreweb.invalid_xml", "Calibre-Web returned invalid OPDS XML.");
        }

        var root = doc.Root;
        if (root is null)
        {
            return ([], null);
        }

        var list = root.Elements(AtomNs + "entry")
            .Select(e => ParseEntry(e, publicUrl))
            .OfType<LibraryItem>()
            .ToList();

        return (list, ResolveNextUrl(root, baseUri));
    }

    private static LibraryItem? ParseEntry(XElement entry, string publicUrl)
    {
        var title = entry.Element(AtomNs + "title")?.Value.Trim();
        if (string.IsNullOrEmpty(title))
        {
            return null;
        }

        var author = entry.Elements(AtomNs + "author")
            .Select(static a => a.Element(AtomNs + "name")?.Value.Trim())
            .FirstOrDefault(static n => !string.IsNullOrEmpty(n)) ?? string.Empty;

        var isbn = ExtractIsbn(entry);
        var bookId = ExtractBookId(entry);
        var id = bookId ?? entry.Element(AtomNs + "id")?.Value.Trim() ?? title;
        var link = string.IsNullOrEmpty(publicUrl)
            ? null
            : !string.IsNullOrEmpty(bookId)
                ? $"{publicUrl}/book/{Uri.EscapeDataString(bookId)}"
                : publicUrl;

        return new LibraryItem(id, title, author, isbn, FilePath: null, link);
    }

    private static string? ResolveNextUrl(XElement root, Uri baseUri)
    {
        var nextHref = root.Elements(AtomNs + "link")
            .FirstOrDefault(static l => string.Equals((string?)l.Attribute("rel"), "next", StringComparison.OrdinalIgnoreCase))
            ?.Attribute("href")?.Value.Trim();

        if (!string.IsNullOrEmpty(nextHref)
            && Uri.TryCreate(baseUri, nextHref, out var nextUri)
            && string.Equals(nextUri.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(nextUri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase)
            && nextUri.Port == baseUri.Port)
        {
            return nextUri.ToString();
        }

        return null;
    }

    private static string? ExtractIsbn(XElement entry)
    {
        foreach (var idEl in entry.Elements(DcNs + "identifier").Concat(entry.Elements(DcLegacyNs + "identifier")))
        {
            var val = idEl.Value.Trim();
            if (val.StartsWith("urn:isbn:", StringComparison.OrdinalIgnoreCase))
            {
                return val["urn:isbn:".Length..].Trim();
            }

            if (val.StartsWith("isbn:", StringComparison.OrdinalIgnoreCase))
            {
                return val["isbn:".Length..].Trim();
            }
        }

        return null;
    }

    private static string? ExtractBookId(XElement entry)
    {
        foreach (var link in entry.Elements(AtomNs + "link"))
        {
            var href = (string?)link.Attribute("href");
            if (string.IsNullOrEmpty(href))
            {
                continue;
            }

            var match = BookPathIdRegex().Match(href);
            if (match.Success)
            {
                return match.Groups["id"].Value;
            }
        }

        var entryId = entry.Element(AtomNs + "id")?.Value;
        if (!string.IsNullOrEmpty(entryId))
        {
            var match = BookPathIdRegex().Match(entryId);
            if (match.Success)
            {
                return match.Groups["id"].Value;
            }
        }

        return null;
    }

    private static void ApplyBasicAuth(HttpRequestMessage req, string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) && string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var raw = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", raw);
    }

    [GeneratedRegex(
        @"/(?:opds/download|book|opds/cover)/(?<id>[0-9]+)(?:/|$|\?)",
        RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex BookPathIdRegex();
}
