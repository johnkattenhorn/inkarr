using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Inkarr.Features.Opds;

internal static class OpdsXmlBuilder
{
    public const string NavigationMediaType = "application/atom+xml;profile=opds-catalog;kind=navigation; charset=utf-8";
    public const string AcquisitionMediaType = "application/atom+xml;profile=opds-catalog;kind=acquisition; charset=utf-8";
    public const string OpenSearchMediaType = "application/opensearchdescription+xml; charset=utf-8";

    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace Opds = "http://opds-spec.org/2010/catalog";
    private static readonly XNamespace OpenSearch = "http://a9.com/-/spec/opensearch/1.1/";

    public static string BuildRootNavigationFeed(string baseUrl, DateTimeOffset updatedAt)
    {
        var updated = FormatTimestamp(updatedAt);
        var feed = new XElement(
            Atom + "feed",
            new XAttribute(XNamespace.Xmlns + "opds", Opds.NamespaceName),
            new XElement(Atom + "id", "urn:inkarr:opds:root"),
            new XElement(Atom + "title", "Inkarr eBook Library"),
            new XElement(Atom + "updated", updated),
            new XElement(Atom + "author", new XElement(Atom + "name", "Inkarr")),
            BuildLink("self", $"{baseUrl}/opds", "application/atom+xml;profile=opds-catalog;kind=navigation"),
            BuildLink("start", $"{baseUrl}/opds", "application/atom+xml;profile=opds-catalog;kind=navigation"),
            BuildLink("search", $"{baseUrl}/opds/opensearch.xml", "application/opensearchdescription+xml"),
            BuildNavEntry("urn:inkarr:opds:my-requests", "My Requested Books", "Books you requested that are ready to read.", $"{baseUrl}/opds/my-requests", updated),
            BuildNavEntry("urn:inkarr:opds:recent", "Recently Added", "Newest eBooks in the library.", $"{baseUrl}/opds/recent", updated),
            BuildNavEntry("urn:inkarr:opds:all", "All Library Books", "Browse every downloadable eBook.", $"{baseUrl}/opds/all", updated));

        return Serialize(feed);
    }

    public static string BuildAcquisitionFeed(
        string baseUrl,
        string feedId,
        string title,
        string selfHref,
        DateTimeOffset updatedAt,
        IReadOnlyList<OpdsBookEntry> entries,
        string? nextHref = null,
        string? prevHref = null)
    {
        var updated = FormatTimestamp(updatedAt);
        var feed = new XElement(
            Atom + "feed",
            new XAttribute(XNamespace.Xmlns + "opds", Opds.NamespaceName),
            new XElement(Atom + "id", SanitizeXmlText(feedId)),
            new XElement(Atom + "title", SanitizeXmlText(title)),
            new XElement(Atom + "updated", updated),
            new XElement(Atom + "author", new XElement(Atom + "name", "Inkarr")),
            BuildLink("self", selfHref, "application/atom+xml;profile=opds-catalog;kind=acquisition"),
            BuildLink("start", $"{baseUrl}/opds", "application/atom+xml;profile=opds-catalog;kind=navigation"),
            BuildLink("search", $"{baseUrl}/opds/opensearch.xml", "application/opensearchdescription+xml"));

        if (!string.IsNullOrEmpty(prevHref))
        {
            feed.Add(BuildLink("previous", prevHref, "application/atom+xml;profile=opds-catalog;kind=acquisition"));
        }

        if (!string.IsNullOrEmpty(nextHref))
        {
            feed.Add(BuildLink("next", nextHref, "application/atom+xml;profile=opds-catalog;kind=acquisition"));
        }

        foreach (var item in entries)
        {
            var entry = new XElement(
                Atom + "entry",
                new XElement(Atom + "id", $"urn:inkarr:book:{SanitizeXmlText(item.Key)}"),
                new XElement(Atom + "title", SanitizeXmlText(item.Title)),
                new XElement(Atom + "updated", FormatTimestamp(item.UpdatedAt)),
                new XElement(
                    Atom + "author",
                    new XElement(Atom + "name", SanitizeXmlText(string.IsNullOrWhiteSpace(item.Author) ? "Unknown Author" : item.Author))),
                new XElement(
                    Atom + "link",
                    new XAttribute("rel", "http://opds-spec.org/acquisition"),
                    new XAttribute("href", $"{baseUrl}/opds/books/{Uri.EscapeDataString(item.Key)}/download"),
                    new XAttribute("type", item.ContentType),
                    new XAttribute("length", item.FileSizeBytes.ToString(CultureInfo.InvariantCulture))));

            if (!string.IsNullOrWhiteSpace(item.Summary))
            {
                entry.Add(new XElement(Atom + "summary", SanitizeXmlText(item.Summary)));
            }

            feed.Add(entry);
        }

        return Serialize(feed);
    }

    public static string BuildOpenSearchDescription(string baseUrl)
    {
        var doc = new XElement(
            OpenSearch + "OpenSearchDescription",
            new XElement(OpenSearch + "ShortName", "Inkarr"),
            new XElement(OpenSearch + "Description", "Search Inkarr eBook Library"),
            new XElement(
                OpenSearch + "Url",
                new XAttribute("type", "application/atom+xml;profile=opds-catalog;kind=acquisition"),
                new XAttribute("template", $"{baseUrl}/opds/search?q={{searchTerms}}")));

        return Serialize(doc);
    }

    private static XElement BuildNavEntry(string id, string title, string summary, string href, string updated) =>
        new(
            Atom + "entry",
            new XElement(Atom + "id", id),
            new XElement(Atom + "title", title),
            new XElement(Atom + "updated", updated),
            new XElement(Atom + "content", new XAttribute("type", "text"), summary),
            BuildLink("subsection", href, "application/atom+xml;profile=opds-catalog;kind=acquisition"));

    private static XElement BuildLink(string rel, string href, string type) =>
        new(
            Atom + "link",
            new XAttribute("rel", rel),
            new XAttribute("href", href),
            new XAttribute("type", type));

    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string SanitizeXmlText(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (XmlConvert.IsXmlChar(ch))
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static string Serialize(XElement root)
    {
        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        using var sw = new Utf8StringWriter();
        doc.Save(sw, SaveOptions.DisableFormatting);
        return sw.ToString();
    }

    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
