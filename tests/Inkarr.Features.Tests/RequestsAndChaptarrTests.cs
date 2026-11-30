using System.Net;
using System.Text;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Auth;
using Inkarr.Features.Requests;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Time.Testing;

namespace Inkarr.Features.Tests;

internal sealed class RequestsAndChaptarrTests : IAsyncDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"inkarr-req-{Guid.NewGuid():N}");
    private readonly string _dbPath;
    private readonly string _libraryDir;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 29, 14, 0, 0, TimeSpan.Zero));
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private InkarrDbContext? _db;

    public RequestsAndChaptarrTests()
    {
        Directory.CreateDirectory(_tempRoot);
        _dbPath = Path.Combine(_tempRoot, "inkarr.db");
        _libraryDir = Path.Combine(_tempRoot, "ebooks");
        Directory.CreateDirectory(_libraryDir);
    }

    [Test]
    public async Task Auto_approved_request_dispatches_ebook_only_to_chaptarr_and_poll_marks_available_in_booklore()
    {
        var db = await CreateContextAsync();
        var user = await SeedOwnerAndIntegrationsAsync(db);
        var epubPath = Path.Combine(_libraryDir, "Project Hail Mary.epub");
        await File.WriteAllBytesAsync(epubPath, "PK\x03\x04fake-epub"u8.ToArray());

        var probe = new IntegrationProbe();
        using var http = new StubHttpMessageHandler(probe.HandleAsync);
        var (catalog, chaptarr, indexers, downloadClients, library) = CreateServices(http);
        var secrets = new PassThroughSecrets();
        var libPathOpts = new LibraryPathOptions(_libraryDir);

        var createHandler = new CreateBookRequest.Handler(db, secrets, catalog, chaptarr, indexers, downloadClients, library, libPathOpts, _clock);
        var created = await createHandler.HandleAsync(
            new CreateBookRequest.Request(UserSummary.From(user), BookRef.From("hc:427390"), EbookFormat.Epub),
            CancellationToken.None);

        await Assert.That(created.IsError).IsFalse();
        await Assert.That(created.Value.Request.Status).IsEqualTo("Downloading");
        await Assert.That(created.Value.Request.AcquisitionClient).IsEqualTo("chaptarr");
        await Assert.That(probe.BookSearchTriggered).IsTrue();
        await Assert.That(probe.LookupQuery).Contains("hc%3A427390");
        await Assert.That(probe.PostedBookBody!).Contains("\"ebookMonitored\":true");
        await Assert.That(probe.PostedBookBody!).Contains("\"audiobookMonitored\":false");
        await Assert.That(probe.PostedBookBody!).Contains("\"mediaType\":\"ebook\"");

        var pollHandler = new PollActiveRequests.Handler(db, secrets, chaptarr, indexers, downloadClients, library, libPathOpts, _clock);
        var polled = await pollHandler.HandleAsync(new PollActiveRequests.Request(), CancellationToken.None);

        await Assert.That(polled.IsError).IsFalse();
        await Assert.That(polled.Value.CompletedCount).IsEqualTo(1);
        await Assert.That(probe.BookLoreScanTriggered).IsTrue();

        var updatedReq = await db.Requests.SingleAsync();
        await Assert.That(updatedReq.Status).IsEqualTo(RequestStatus.Available);
        await Assert.That(updatedReq.LibraryLink).IsEqualTo("https://books.example.com/book/55");
        await Assert.That(updatedReq.ImportedFilePath).IsEqualTo(epubPath);

        var dl = await new GetRequestDownloadFile.Handler(db, libPathOpts)
            .HandleAsync(new GetRequestDownloadFile.Request(updatedReq.Id), CancellationToken.None);
        await Assert.That(dl.IsError).IsFalse();
        await Assert.That(dl.Value.ContentType).IsEqualTo("application/epub+zip");
        await Assert.That(dl.Value.FileName).IsEqualTo("Project Hail Mary.epub");
    }

    [Test]
    public async Task Download_refuses_file_outside_library_root()
    {
        var db = await CreateContextAsync();
        var req = BookRequest.Create(BookRef.From("hc:1"), "Secret", "Anon", EbookFormat.Epub, UserId.New(), true, _clock.GetUtcNow()).Value;
        req.MarkAvailable("1", null, Path.Combine(_tempRoot, "escaped.epub"), _clock.GetUtcNow());
        db.Requests.Add(req);
        await db.SaveChangesAsync();

        var downloadHandler = new GetRequestDownloadFile.Handler(db, new LibraryPathOptions(_libraryDir));
        var res = await downloadHandler.HandleAsync(new GetRequestDownloadFile.Request(req.Id), CancellationToken.None);

        await Assert.That(res.IsError).IsTrue();
    }

    private async Task<User> SeedOwnerAndIntegrationsAsync(InkarrDbContext db)
    {
        var user = User.CreateOwner("john", "john@example.com", "hash", _clock.GetUtcNow()).Value;
        db.Users.Add(user);

        var catSettings = CatalogSettings.CreateDefault(_clock.GetUtcNow());
        catSettings.Update("hc-key", null, "en", ["Science Fiction"], [], 15, _clock.GetUtcNow());
        db.CatalogSettings.Add(catSettings);

        var chaptarrSettings = ChaptarrSettings.CreateDefault(_clock.GetUtcNow());
        chaptarrSettings.Update(true, "http://chaptarr.local:8787", "chap-key", "/books/ebooks", 2, 3, "/books/ebooks", _libraryDir, _clock.GetUtcNow());
        db.ChaptarrSettings.Add(chaptarrSettings);

        var libSettings = LibrarySettings.CreateDefault(_clock.GetUtcNow());
        libSettings.Update("BookLore", "http://booklore.local:6060", "https://books.example.com", "bl-token", "1", _clock.GetUtcNow());
        db.LibrarySettings.Add(libSettings);
        await db.SaveChangesAsync();
        return user;
    }

    private (
        CompositeCatalogService Catalog,
        ChaptarrClient Chaptarr,
        CompositeIndexerService Indexers,
        DownloadClientRouter DownloadClients,
        CompositeLibraryService Library) CreateServices(HttpMessageHandler http)
    {
        var factory = new SingleHandlerHttpClientFactory(http);
        var catalog = new CompositeCatalogService(
            new HardcoverCatalogClient(factory, _clock),
            new OpenLibraryCatalogClient(factory),
            new GoogleBooksCatalogClient(factory),
            _cache);
        var chaptarr = new ChaptarrClient(factory);
        var indexers = new CompositeIndexerService(new ProwlarrIndexerClient(factory), new NewznabIndexerClient(factory));
        var downloadClients = new DownloadClientRouter(
        [
            new SabnzbdDownloadClient(factory),
            new QBittorrentDownloadClient(factory),
            new NzbgetDownloadClient(factory),
            new TransmissionDownloadClient(factory),
            new DelugeDownloadClient(factory),
        ]);
        var library = new CompositeLibraryService(
            [
                new BookLoreLibraryClient(factory),
                new AudiobookshelfLibraryClient(factory),
                new KavitaLibraryClient(factory, _cache),
                new KomgaLibraryClient(factory),
                new CalibreWebLibraryClient(factory),
            ],
            _cache);
        return (catalog, chaptarr, indexers, downloadClients, library);
    }

    private async Task<InkarrDbContext> CreateContextAsync()
    {
        var conn = new SqliteConnectionStringBuilder { DataSource = _dbPath }.ToString();
        var options = new DbContextOptionsBuilder<InkarrDbContext>().UseSqlite(conn).Options;
        var db = new InkarrDbContext(options);
        await db.Database.EnsureCreatedAsync();
        _db = db;
        return db;
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public async ValueTask DisposeAsync()
    {
        _cache.Dispose();
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    private sealed class IntegrationProbe
    {
        private bool _bookLoreHasBook;

        public string LookupQuery { get; private set; } = string.Empty;
        public string? PostedBookBody { get; private set; }
        public bool BookSearchTriggered { get; private set; }
        public bool BookLoreScanTriggered { get; private set; }

        public async Task<HttpResponseMessage> HandleAsync(HttpRequestMessage req)
        {
            var host = req.RequestUri!.Host;
            var pathAndQuery = req.RequestUri.PathAndQuery;

            if (host.Contains("hardcover.app", StringComparison.Ordinal))
            {
                return JsonResponse("""
                    {
                      "data": {
                        "books": [{
                          "id": 427390,
                          "title": "Project Hail Mary",
                          "slug": "project-hail-mary",
                          "pages": 496,
                          "release_date": "2021-05-04",
                          "contributions": [{"author": {"name": "Andy Weir"}}],
                          "editions": [{"isbn_13": "9780593135204"}]
                        }]
                      }
                    }
                    """);
            }

            if (host.Contains("chaptarr.local", StringComparison.Ordinal))
            {
                return await HandleChaptarrAsync(req, pathAndQuery);
            }

            if (host.Contains("booklore.local", StringComparison.Ordinal))
            {
                return HandleBookLore(req, pathAndQuery);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private async Task<HttpResponseMessage> HandleChaptarrAsync(HttpRequestMessage req, string pathAndQuery)
        {
            if (pathAndQuery.Contains("/book/lookup", StringComparison.Ordinal))
            {
                LookupQuery = pathAndQuery;
                return JsonResponse("""
                    [{
                      "title": "Project Hail Mary",
                      "foreignBookId": "427390",
                      "author": {"authorName": "Andy Weir", "foreignAuthorId": "101"},
                      "editions": [{"foreignEditionId": "e1", "monitored": true}]
                    }]
                    """);
            }

            if (req.Method == HttpMethod.Post && pathAndQuery.EndsWith("/book", StringComparison.Ordinal))
            {
                PostedBookBody = await req.Content!.ReadAsStringAsync();
                return JsonResponse("""{"id": 77, "title": "Project Hail Mary"}""");
            }

            if (req.Method == HttpMethod.Post && pathAndQuery.EndsWith("/command", StringComparison.Ordinal))
            {
                BookSearchTriggered = true;
                return JsonResponse("""{"id": 999}""");
            }

            return pathAndQuery.Contains("/bookfile?bookId=77", StringComparison.Ordinal)
                ? JsonResponse("""[{"path": "/books/ebooks/Project Hail Mary.epub"}]""")
                : JsonResponse("[]");
        }

        private HttpResponseMessage HandleBookLore(HttpRequestMessage req, string pathAndQuery)
        {
            if (req.Method == HttpMethod.Post && pathAndQuery.Contains("/refresh", StringComparison.Ordinal))
            {
                BookLoreScanTriggered = true;
                _bookLoreHasBook = true;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return _bookLoreHasBook
                ? JsonResponse("""[{"id": 55, "metadata": {"title": "Project Hail Mary", "authors": ["Andy Weir"], "isbn13": "9780593135204"}}]""")
                : JsonResponse("[]");
        }
    }

    private sealed class PassThroughSecrets : ISecretProtector
    {
        public string Protect(string plaintext) => plaintext;
        public string Unprotect(string protectedValue) => protectedValue;
    }

    private sealed class SingleHandlerHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request);
    }
}
