using System.Globalization;
using ErrorOr;
using Inkarr.Domain.Files;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Opds;

public static class GetOpdsFeed
{
    public sealed record Request(
        UserId UserId,
        string FeedKind,
        string BaseAddress,
        string? Query = null,
        int Page = 1,
        int PageSize = 50);

    public sealed record Response(string Xml, string ContentType);

    public sealed class Handler(
        InkarrDbContext db,
        LibraryPathOptions libraryPath,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var baseUrl = request.BaseAddress.TrimEnd('/');
            var now = clock.GetUtcNow();
            var kind = request.FeedKind.Trim().ToUpperInvariant();

            return kind switch
            {
                "OPENSEARCH" => new Response(OpdsXmlBuilder.BuildOpenSearchDescription(baseUrl), OpdsXmlBuilder.OpenSearchMediaType),
                "ROOT" => new Response(OpdsXmlBuilder.BuildRootNavigationFeed(baseUrl, now), OpdsXmlBuilder.NavigationMediaType),
                "MY-REQUESTS" => await BuildMyRequestsFeedAsync(request.UserId, baseUrl, now, cancellationToken),
                "RECENT" => BuildRecentFeed(baseUrl, now, ScanLocalEntries()),
                "SEARCH" => BuildSearchFeed(baseUrl, now, ScanLocalEntries(), request.Query),
                _ => BuildPagedAllFeed(baseUrl, now, ScanLocalEntries(), request.Page, request.PageSize),
            };
        }

        private async Task<Response> BuildMyRequestsFeedAsync(
            UserId userId,
            string baseUrl,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var myEntries = await LoadMyRequestEntriesAsync(userId, cancellationToken);
            var xml = OpdsXmlBuilder.BuildAcquisitionFeed(
                baseUrl,
                "urn:inkarr:opds:my-requests",
                "My Requested Books",
                $"{baseUrl}/opds/my-requests",
                now,
                myEntries);
            return new Response(xml, OpdsXmlBuilder.AcquisitionMediaType);
        }

        private static Response BuildRecentFeed(string baseUrl, DateTimeOffset now, List<OpdsBookEntry> allEntries)
        {
            var recent = allEntries.OrderByDescending(static e => e.UpdatedAt).Take(50).ToArray();
            var xml = OpdsXmlBuilder.BuildAcquisitionFeed(
                baseUrl,
                "urn:inkarr:opds:recent",
                "Recently Added",
                $"{baseUrl}/opds/recent",
                now,
                recent);
            return new Response(xml, OpdsXmlBuilder.AcquisitionMediaType);
        }

        private static Response BuildSearchFeed(
            string baseUrl,
            DateTimeOffset now,
            List<OpdsBookEntry> allEntries,
            string? query)
        {
            var q = (query ?? string.Empty).Trim();
            var matches = string.IsNullOrEmpty(q)
                ? []
                : allEntries
                    .Where(e =>
                        e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || e.Author.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(static e => e.Title, StringComparer.OrdinalIgnoreCase)
                    .Take(50)
                    .ToArray();
            var encodedQ = Uri.EscapeDataString(q);
            var xml = OpdsXmlBuilder.BuildAcquisitionFeed(
                baseUrl,
                $"urn:inkarr:opds:search:{encodedQ}",
                string.IsNullOrEmpty(q) ? "Search Results" : $"Search: {q}",
                $"{baseUrl}/opds/search?q={encodedQ}",
                now,
                matches);
            return new Response(xml, OpdsXmlBuilder.AcquisitionMediaType);
        }

        private static Response BuildPagedAllFeed(
            string baseUrl,
            DateTimeOffset now,
            List<OpdsBookEntry> allEntries,
            int requestedPage,
            int requestedPageSize)
        {
            var pageSize = Math.Clamp(requestedPageSize, 1, 100);
            var page = Math.Clamp(requestedPage, 1, 100_000);
            var sorted = allEntries.OrderBy(static e => e.Title, StringComparer.OrdinalIgnoreCase).ToList();
            var skip = (page - 1) * pageSize;
            var slice = sorted.Skip(skip).Take(pageSize).ToArray();

            var nextHref = skip + slice.Length < sorted.Count
                ? string.Create(CultureInfo.InvariantCulture, $"{baseUrl}/opds/all?page={page + 1}&pageSize={pageSize}")
                : null;
            var prevHref = page > 1
                ? string.Create(CultureInfo.InvariantCulture, $"{baseUrl}/opds/all?page={page - 1}&pageSize={pageSize}")
                : null;
            var selfHref = string.Create(CultureInfo.InvariantCulture, $"{baseUrl}/opds/all?page={page}&pageSize={pageSize}");

            var xml = OpdsXmlBuilder.BuildAcquisitionFeed(
                baseUrl,
                string.Create(CultureInfo.InvariantCulture, $"urn:inkarr:opds:all:page:{page}"),
                "All Library Books",
                selfHref,
                now,
                slice,
                nextHref,
                prevHref);
            return new Response(xml, OpdsXmlBuilder.AcquisitionMediaType);
        }

        private async Task<List<OpdsBookEntry>> LoadMyRequestEntriesAsync(UserId userId, CancellationToken cancellationToken)
        {
            var requests = await db.Requests
                .AsNoTracking()
                .Where(r => r.RequestedBy == userId && r.Status == RequestStatus.Available && r.ImportedFilePath != null)
                .ToListAsync(cancellationToken);

            var root = Path.GetFullPath(libraryPath.LibraryDirectory);
            var list = new List<OpdsBookEntry>();
            foreach (var req in requests.OrderByDescending(static r => r.UpdatedAt))
            {
                if (string.IsNullOrWhiteSpace(req.ImportedFilePath))
                {
                    continue;
                }

                var safe = SafeFilePath.ResolveWithinRoot(root, req.ImportedFilePath);
                if (safe.IsError || !File.Exists(safe.Value))
                {
                    continue;
                }

                var info = new FileInfo(safe.Value);
                var relative = Path.GetRelativePath(root, safe.Value);
                list.Add(new OpdsBookEntry(
                    OpdsKeyCodec.EncodeRelativePath(relative),
                    req.Title,
                    req.PrimaryAuthor,
                    req.UpdatedAt,
                    SafeFilePath.GetContentType(safe.Value),
                    info.Length,
                    Summary: $"Requested {req.PreferredFormat}"));
            }

            return list;
        }

        private List<OpdsBookEntry> ScanLocalEntries()
        {
            var root = Path.GetFullPath(libraryPath.LibraryDirectory);
            var scanned = LocalFolderLibraryScanner.Scan(root);
            var list = new List<OpdsBookEntry>(scanned.Count);

            foreach (var item in scanned)
            {
                if (string.IsNullOrWhiteSpace(item.FilePath) || !File.Exists(item.FilePath))
                {
                    continue;
                }

                var info = new FileInfo(item.FilePath);
                var relative = Path.GetRelativePath(root, item.FilePath);
                list.Add(new OpdsBookEntry(
                    OpdsKeyCodec.EncodeRelativePath(relative),
                    item.Title,
                    item.Author,
                    new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
                    SafeFilePath.GetContentType(item.FilePath),
                    info.Length,
                    Summary: SafeFilePath.GetFormatLabel(item.FilePath)));
            }

            return list;
        }
    }
}
