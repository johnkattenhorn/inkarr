using System.Net;
using System.Text;
using Inkarr.Domain.Books;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Auth;
using Inkarr.Features.Follows;
using Inkarr.Features.ReadingLists;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Notifications;
using Inkarr.Infrastructure.Observability;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Time.Testing;

namespace Inkarr.Features.Tests;

internal sealed class Milestone5Tests : IAsyncDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"inkarr-m5-{Guid.NewGuid():N}");
    private readonly string _dbPath;
    private readonly string _libraryDir;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 29, 18, 0, 0, TimeSpan.Zero));
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private InkarrDbContext? _db;

    public Milestone5Tests()
    {
        Directory.CreateDirectory(_tempRoot);
        _dbPath = Path.Combine(_tempRoot, "inkarr.db");
        _libraryDir = Path.Combine(_tempRoot, "ebooks");
        Directory.CreateDirectory(_libraryDir);
    }

    [Test]
    public async Task Follow_check_auto_requests_new_book_and_dispatches_discord_and_ntfy_alerts()
    {
        var db = await CreateContextAsync();
        var user = User.CreateOwner("john", "john@example.com", "hash", _clock.GetUtcNow()).Value;
        db.Users.Add(user);

        var notifySettings = NotificationSettings.CreateDefault(_clock.GetUtcNow());
        notifySettings.Update(true, "https://discord.com/api/webhooks/123/secret-token", true, "https://ntfy.example.com", "inkarr", "ntfy-tok", true, true, true, _clock.GetUtcNow());
        db.NotificationSettings.Add(notifySettings);
        await db.SaveChangesAsync();

        var probe = new Milestone5Probe();
        using var http = new StubHttpMessageHandler(probe.HandleAsync);
        var factory = new SingleHandlerHttpClientFactory(http);
        var catalog = new CompositeCatalogService(
            new HardcoverCatalogClient(factory, _clock),
            new OpenLibraryCatalogClient(factory),
            new GoogleBooksCatalogClient(factory),
            _cache);
        var chaptarr = new ChaptarrClient(factory);
        var indexers = new CompositeIndexerService(new ProwlarrIndexerClient(factory), new NewznabIndexerClient(factory));
        var clients = new DownloadClientRouter([]);
        var notifications = new NotificationService(factory);
        var secrets = new PassThroughSecrets();

        // Create follow while author has 1 book -> seeded as seen
        var createdFollow = await new CreateFollow.Handler(db, secrets, catalog, _clock)
            .HandleAsync(new CreateFollow.Request(UserSummary.From(user), "Author", "Andy Weir", AutoRequest: true), CancellationToken.None);
        await Assert.That(createdFollow.IsError).IsFalse();
        await Assert.That(createdFollow.Value.Follow.SeenCount).IsEqualTo(1);

        // New book appears on Open Library -> CheckFollows auto-requests it and fires Discord + ntfy
        probe.IncludeSecondBook = true;
        catalog.InvalidateCache();
        var checkedRes = await new CheckFollows.Handler(db, secrets, catalog, chaptarr, indexers, clients, notifications, _clock)
            .HandleAsync(new CheckFollows.Request(user.Id), CancellationToken.None);

        await Assert.That(checkedRes.IsError).IsFalse();
        await Assert.That(checkedRes.Value.NewBooksRequested).IsEqualTo(1);
        await Assert.That(probe.DiscordHits).IsEqualTo(1);
        await Assert.That(probe.NtfyHits).IsEqualTo(1);
        await Assert.That(await db.Requests.CountAsync()).IsEqualTo(1);
    }

    [Test]
    public async Task Goodreads_csv_import_and_request_links_entry_and_log_buffer_redacts_secrets()
    {
        var db = await CreateContextAsync();
        var user = User.CreateOwner("john", "john@example.com", "hash", _clock.GetUtcNow()).Value;
        db.Users.Add(user);
        await db.SaveChangesAsync();

        const string csv = """"
            Book Id,Title,Author,ISBN13,Exclusive Shelf
            42,Children of Time,Adrian Tchaikovsky,"=""9781447273301""",to-read
            """";

        var imported = await new ImportGoodreadsCsv.Handler(db, _clock)
            .HandleAsync(new ImportGoodreadsCsv.Request(UserSummary.From(user), csv, ToReadOnly: true), CancellationToken.None);
        await Assert.That(imported.IsError).IsFalse();
        await Assert.That(imported.Value.ImportedCount).IsEqualTo(1);

        var entry = await db.ReadingListEntries.SingleAsync();
        using var http = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"docs":[]}""", Encoding.UTF8, "application/json"),
        }));
        var factory = new SingleHandlerHttpClientFactory(http);
        var catalog = new CompositeCatalogService(
            new HardcoverCatalogClient(factory, _clock),
            new OpenLibraryCatalogClient(factory),
            new GoogleBooksCatalogClient(factory),
            _cache);
        var reqRes = await new RequestReadingListEntry.Handler(
            db,
            new PassThroughSecrets(),
            catalog,
            new ChaptarrClient(factory),
            new CompositeIndexerService(new ProwlarrIndexerClient(factory), new NewznabIndexerClient(factory)),
            new DownloadClientRouter([]),
            new LibraryPathOptions(_libraryDir),
            _clock).HandleAsync(new RequestReadingListEntry.Request(entry.Id, UserSummary.From(user), EbookFormat.Epub), CancellationToken.None);

        await Assert.That(reqRes.IsError).IsFalse();

        var ring = new InMemoryLogRingBuffer();
        ring.Add(_clock.GetUtcNow(), "Information", "Test", "Called https://discord.com/api/webhooks/12345/superSecretTok with Bearer abc.def.ghi&apikey=mySecretKey");
        var recent = ring.GetRecent();
        await Assert.That(recent[0].Message).DoesNotContain("superSecretTok");
        await Assert.That(recent[0].Message).DoesNotContain("abc.def.ghi");
        await Assert.That(recent[0].Message).DoesNotContain("mySecretKey");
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

    private sealed class Milestone5Probe
    {
        public bool IncludeSecondBook { get; set; }
        public int DiscordHits { get; private set; }
        public int NtfyHits { get; private set; }

        public Task<HttpResponseMessage> HandleAsync(HttpRequestMessage req)
        {
            var host = req.RequestUri!.Host;
            if (host.Contains("openlibrary.org", StringComparison.Ordinal))
            {
                var json = IncludeSecondBook
                    ? """{"docs":[{"key":"/works/OL1W","title":"The Martian","author_name":["Andy Weir"]},{"key":"/works/OL2W","title":"Project Hail Mary","author_name":["Andy Weir"]}]}"""
                    : """{"docs":[{"key":"/works/OL1W","title":"The Martian","author_name":["Andy Weir"]}]}""";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                });
            }

            if (host.Contains("discord.com", StringComparison.Ordinal))
            {
                DiscordHits++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            }

            if (host.Contains("ntfy.example.com", StringComparison.Ordinal))
            {
                NtfyHits++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            });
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
