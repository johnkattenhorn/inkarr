using System.Net;
using System.Text;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Auth;
using Inkarr.Features.Requests;
using Inkarr.Infrastructure.Acquisition;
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

internal sealed class IndexersAndDownloadsTests : IAsyncDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"inkarr-m4-{Guid.NewGuid():N}");
    private readonly string _dbPath;
    private readonly string _libraryDir;
    private readonly string _downloadsDir;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 29, 16, 0, 0, TimeSpan.Zero));
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private InkarrDbContext? _db;

    public IndexersAndDownloadsTests()
    {
        Directory.CreateDirectory(_tempRoot);
        _dbPath = Path.Combine(_tempRoot, "inkarr.db");
        _libraryDir = Path.Combine(_tempRoot, "ebooks");
        _downloadsDir = Path.Combine(_tempRoot, "downloads");
        Directory.CreateDirectory(_libraryDir);
        Directory.CreateDirectory(_downloadsDir);
    }

    [Test]
    public async Task Newznab_rejects_xxe_dtd_payload_safely()
    {
        const string xxeXml = """
            <?xml version="1.0"?>
            <!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
            <rss><channel><item><title>&xxe;</title></item></channel></rss>
            """;

        using var http = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(xxeXml, Encoding.UTF8, "application/xml"),
        }));

        var client = new NewznabIndexerClient(new SingleHandlerHttpClientFactory(http));
        var res = await client.SearchAsync("http://newznab.local", "key", "7020", "Dune", CancellationToken.None);

        await Assert.That(res.IsError).IsTrue();
        await Assert.That(res.FirstError.Code).IsEqualTo("newznab.invalid_xml");
    }

    [Test]
    public async Task Search_scores_releases_and_grab_plus_poll_imports_ebook_safely()
    {
        var db = await CreateContextAsync();
        var user = await SeedDirectStackAsync(db);

        var jobFolder = Path.Combine(_downloadsDir, "dune-job");
        Directory.CreateDirectory(jobFolder);
        await File.WriteAllBytesAsync(Path.Combine(jobFolder, "Dune.epub"), "PK\x03\x04dune"u8.ToArray());
        await File.WriteAllBytesAsync(Path.Combine(jobFolder, "readme.exe"), "MZ"u8.ToArray());

        var probe = new DirectStackProbe(jobFolder);
        using var http = new StubHttpMessageHandler(probe.HandleAsync);
        var (chaptarr, indexers, clients, library) = CreateServices(http);
        var secrets = new PassThroughSecrets();
        var libPath = new LibraryPathOptions(_libraryDir);

        var manual = await new CreateManualBookRequest.Handler(db, secrets, chaptarr, indexers, clients, libPath, _clock)
            .HandleAsync(new CreateManualBookRequest.Request(UserSummary.From(user), "Dune", "Frank Herbert", "9780441172719", EbookFormat.Epub), CancellationToken.None);
        await Assert.That(manual.IsError).IsFalse();
        await Assert.That(manual.Value.Request.BookRef.Value.StartsWith("manual:", StringComparison.Ordinal)).IsTrue();

        var search = await new SearchRequestReleases.Handler(db, secrets, indexers, _clock)
            .HandleAsync(new SearchRequestReleases.Request(manual.Value.Request.Id, null), CancellationToken.None);
        await Assert.That(search.IsError).IsFalse();
        await Assert.That(search.Value.Releases.Count).IsEqualTo(2);
        await Assert.That(search.Value.Releases[0].Title).Contains("EPUB");
        await Assert.That(search.Value.Releases[0].AutoPickAllowed).IsTrue();
        await Assert.That(search.Value.Releases[1].AutoPickAllowed).IsFalse(); // MP3 audiobook blocked

        var top = search.Value.Releases[0];
        var grabbed = await new GrabRelease.Handler(db, secrets, clients, libPath, _clock)
            .HandleAsync(new GrabRelease.Request(manual.Value.Request.Id, UserSummary.From(user), top.Protocol, top.DownloadUri.AbsoluteUri, top.Title), CancellationToken.None);
        await Assert.That(grabbed.IsError).IsFalse();
        await Assert.That(grabbed.Value.Request.AcquisitionClient).IsEqualTo("sabnzbd");

        // Advance 35m while still downloading at 25% -> stall flagged
        probe.CompleteDownload = false;
        _clock.Advance(TimeSpan.FromMinutes(35));
        var pollStall = await new PollActiveRequests.Handler(db, secrets, chaptarr, indexers, clients, library, libPath, _clock)
            .HandleAsync(new PollActiveRequests.Request(), CancellationToken.None);
        await Assert.That(pollStall.IsError).IsFalse();
        var stalledReq = await db.Requests.SingleAsync();
        await Assert.That(stalledReq.IsStalled).IsTrue();

        // Complete download -> SafeEbookImporter copies Dune.epub to LIBRARY_DIR/Frank Herbert/Dune/Dune.epub
        probe.CompleteDownload = true;
        var pollDone = await new PollActiveRequests.Handler(db, secrets, chaptarr, indexers, clients, library, libPath, _clock)
            .HandleAsync(new PollActiveRequests.Request(), CancellationToken.None);
        await Assert.That(pollDone.Value.CompletedCount).IsEqualTo(1);

        var finalReq = await db.Requests.SingleAsync();
        await Assert.That(finalReq.Status).IsEqualTo(RequestStatus.Available);
        await Assert.That(finalReq.ImportedFilePath).IsNotNull();
        await Assert.That(File.Exists(finalReq.ImportedFilePath!)).IsTrue();
        await Assert.That(finalReq.ImportedFilePath!.EndsWith(".epub", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Poll_automatically_retries_not_found_request_after_backoff()
    {
        var db = await CreateContextAsync();
        await SeedDirectStackAsync(db, autoPick: true);

        var req = BookRequest.Create(BookRef.From("manual:retry1"), "Dune", "Frank Herbert", EbookFormat.Epub, UserId.New(), true, _clock.GetUtcNow()).Value;
        req.MarkNotFound("no_auto_pick_release", _clock.GetUtcNow());
        db.Requests.Add(req);
        await db.SaveChangesAsync();

        var probe = new DirectStackProbe(_downloadsDir);
        using var http = new StubHttpMessageHandler(probe.HandleAsync);
        var (chaptarr, indexers, clients, library) = CreateServices(http);
        var poll = new PollActiveRequests.Handler(db, new PassThroughSecrets(), chaptarr, indexers, clients, library, new LibraryPathOptions(_libraryDir), _clock);

        _clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromMinutes(1)));
        var res = await poll.HandleAsync(new PollActiveRequests.Request(), CancellationToken.None);

        await Assert.That(res.IsError).IsFalse();
        var updated = await db.Requests.SingleAsync();
        await Assert.That(updated.RetryCount).IsEqualTo(1);
        await Assert.That(updated.Status).IsEqualTo(RequestStatus.Downloading);
        await Assert.That(updated.AcquisitionClient).IsEqualTo("sabnzbd");
    }

    private async Task<User> SeedDirectStackAsync(InkarrDbContext db, bool autoPick = false)
    {
        var user = User.CreateOwner("john", "john@example.com", "hash", _clock.GetUtcNow()).Value;
        db.Users.Add(user);

        var idx = IndexerSettings.CreateDefault(_clock.GetUtcNow());
        idx.Update(true, "http://prowlarr.local:9696", "p-key", "7020,7000", false, string.Empty, null, "7020", autoPick, false, 50, _clock.GetUtcNow());
        db.IndexerSettings.Add(idx);

        var sab = DownloadClientSettings.CreateDefault("sabnzbd", 1, _clock.GetUtcNow()).Value;
        sab.Update(true, 1, "http://sab.local:8080", string.Empty, "sab-key", "ebooks", "/remote-dl", _downloadsDir, _clock.GetUtcNow());
        db.DownloadClientSettings.Add(sab);

        await db.SaveChangesAsync();
        return user;
    }

    private (ChaptarrClient Chaptarr, CompositeIndexerService Indexers, DownloadClientRouter Clients, CompositeLibraryService Library) CreateServices(HttpMessageHandler http)
    {
        var factory = new SingleHandlerHttpClientFactory(http);
        return (
            new ChaptarrClient(factory),
            new CompositeIndexerService(new ProwlarrIndexerClient(factory), new NewznabIndexerClient(factory)),
            new DownloadClientRouter([new SabnzbdDownloadClient(factory), new QBittorrentDownloadClient(factory)]),
            new CompositeLibraryService(
                [
                    new BookLoreLibraryClient(factory),
                    new AudiobookshelfLibraryClient(factory),
                    new KavitaLibraryClient(factory, _cache),
                    new KomgaLibraryClient(factory),
                    new CalibreWebLibraryClient(factory),
                ],
                _cache));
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

    private sealed class DirectStackProbe(string localJobDir)
    {
        public bool CompleteDownload { get; set; }

        public Task<HttpResponseMessage> HandleAsync(HttpRequestMessage req)
        {
            var host = req.RequestUri!.Host;
            var pq = req.RequestUri.PathAndQuery;

            if (host.Contains("prowlarr.local", StringComparison.Ordinal))
            {
                const string json = """
                    [
                      {
                        "guid": "g1",
                        "title": "Dune - Frank Herbert [EPUB] English",
                        "indexer": "NZBGeek",
                        "protocol": "usenet",
                        "downloadUrl": "https://nzb.example.com/1.nzb",
                        "size": 2400000
                      },
                      {
                        "guid": "g2",
                        "title": "Dune - Frank Herbert Unabridged Audiobook MP3",
                        "indexer": "NZBGeek",
                        "protocol": "usenet",
                        "downloadUrl": "https://nzb.example.com/2.nzb",
                        "size": 450000000
                      }
                    ]
                    """;
                return Task.FromResult(Json(json));
            }

            if (host.Contains("sab.local", StringComparison.Ordinal))
            {
                if (pq.Contains("mode=addurl", StringComparison.Ordinal))
                {
                    return Task.FromResult(Json("""{"status": true, "nzo_ids": ["SABnzbd_nzo_123"]}"""));
                }

                if (pq.Contains("mode=queue", StringComparison.Ordinal))
                {
                    return Task.FromResult(CompleteDownload
                        ? Json("""{"queue": {"slots": []}}""")
                        : Json("""{"queue": {"slots": [{"nzo_id": "SABnzbd_nzo_123", "percentage": "0", "timeleft": "0:10:00"}]}}"""));
                }

                if (pq.Contains("mode=history", StringComparison.Ordinal))
                {
                    var remoteStorage = "/remote-dl/" + Path.GetFileName(localJobDir);
                    const string template = """{"history": {"slots": [{"nzo_id": "SABnzbd_nzo_123", "status": "Completed", "storage": "__STORAGE__"}]}}""";
                    return Task.FromResult(Json(template.Replace("__STORAGE__", remoteStorage, StringComparison.Ordinal)));
                }
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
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
