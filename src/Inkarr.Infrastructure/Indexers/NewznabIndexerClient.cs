using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Indexers;

public sealed class NewznabIndexerClient(IHttpClientFactory httpClientFactory)
{
    public const string HttpClientName = "newznab";
    private static readonly XNamespace NewznabNs = "http://www.newznab.com/DTD/2010/feeds/attributes/";

    public async Task<ErrorOr<IndexerTestResult>> TestAsync(
        string serverAddress,
        string apiKey,
        string categories,
        CancellationToken cancellationToken)
    {
        var result = await SearchAsync(serverAddress, apiKey, categories, "epub", cancellationToken);
        if (result.IsError)
        {
            return result.Errors;
        }

        return new IndexerTestResult("Newznab", $"Newznab responded with {result.Value.Count} sample release(s).", result.Value.Count);
    }

    public async Task<ErrorOr<IReadOnlyList<IndexedRelease>>> SearchAsync(
        string serverAddress,
        string apiKey,
        string categories,
        string query,
        CancellationToken cancellationToken)
    {
        var baseUrl = serverAddress.Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(baseUrl))
        {
            return Array.Empty<IndexedRelease>();
        }

        var endpoint = baseUrl.EndsWith("/api", StringComparison.OrdinalIgnoreCase) ? baseUrl : $"{baseUrl}/api";
        var cats = string.IsNullOrWhiteSpace(categories) ? "7020,7000" : categories.Trim();
        var url = $"{endpoint}?t=search&q={Uri.EscapeDataString(query)}&cat={Uri.EscapeDataString(cats)}&apikey={Uri.EscapeDataString(apiKey)}";

        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Absolute));
        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            if (!res.IsSuccessStatusCode)
            {
                return UpstreamError.Transient("newznab.http_error", $"Newznab returned HTTP {(int)res.StatusCode}.");
            }

            await using var stream = await res.Content.ReadAsStreamAsync(cancellationToken);
            return ParseRssSafely(stream);
        }
        catch (XmlException)
        {
            return UpstreamError.Transient("newznab.invalid_xml", "Newznab returned malformed or unsafe XML.");
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("newznab.unreachable", "Unable to reach Newznab indexer.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("newznab.timeout", "Newznab search timed out.");
        }
    }

    internal static List<IndexedRelease> ParseRssSafely(Stream xmlStream)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = 4_000_000,
            IgnoreComments = true,
        };

        using var reader = XmlReader.Create(xmlStream, settings);
        var doc = XDocument.Load(reader);
        var channelTitle = doc.Root?.Element("channel")?.Element("title")?.Value?.Trim();
        var indexerName = string.IsNullOrEmpty(channelTitle) ? "Newznab" : channelTitle;

        var list = new List<IndexedRelease>();
        var items = doc.Root?.Element("channel")?.Elements("item") ?? [];
        foreach (var item in items)
        {
            var parsed = ParseItem(item, indexerName);
            if (parsed is not null)
            {
                list.Add(parsed);
            }
        }

        return list;
    }

    private static IndexedRelease? ParseItem(XElement item, string indexerName)
    {
        var title = item.Element("title")?.Value?.Trim();
        var enclosure = item.Element("enclosure");
        var downloadUri = ProwlarrIndexerClient.TryParseDownloadUri(enclosure?.Attribute("url")?.Value ?? item.Element("link")?.Value);
        if (string.IsNullOrWhiteSpace(title) || downloadUri is null)
        {
            return null;
        }

        var guid = item.Element("guid")?.Value?.Trim() ?? downloadUri.AbsoluteUri;
        var infoUri = CatalogUri.TryParseHttp(item.Element("comments")?.Value ?? item.Element("link")?.Value);
        var size = long.TryParse(enclosure?.Attribute("length")?.Value, CultureInfo.InvariantCulture, out var len) ? len : 0;
        var pubDate = DateTimeOffset.TryParse(item.Element("pubDate")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt)
            ? dt
            : (DateTimeOffset?)null;

        if (size <= 0)
        {
            var sizeAttr = item.Elements(NewznabNs + "attr")
                .FirstOrDefault(static a => string.Equals(a.Attribute("name")?.Value, "size", StringComparison.OrdinalIgnoreCase))
                ?.Attribute("value")?.Value;
            if (long.TryParse(sizeAttr, CultureInfo.InvariantCulture, out var attrSize))
            {
                size = attrSize;
            }
        }

        return new IndexedRelease(guid, title, indexerName, "usenet", downloadUri, infoUri, size, null, pubDate);
    }
}
