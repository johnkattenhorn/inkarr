using System.Net;
using System.Text;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Catalog;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Time.Testing;

namespace Inkarr.Features.Tests;

internal sealed class CatalogTests : IAsyncDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"inkarr-cat-{Guid.NewGuid():N}.db");
    private readonly string _tempLibDir = Path.Combine(Path.GetTempPath(), $"inkarr-lib-{Guid.NewGuid():N}");
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private InkarrDbContext? _db;

    [Test]
    public async Task Search_falls_back_from_hardcover_error_to_open_library_and_google_books()
    {
        using var handler = new StubHttpMessageHandler(req =>
        {
            if (req.RequestUri!.Host.Contains("hardcover.app", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            if (req.RequestUri.Host.Contains("openlibrary.org", StringComparison.Ordinal))
            {
                return JsonResponse("""{"docs":[]}""");
            }

            return JsonResponse("""
                {
                  "items": [{
                    "id": "gbVol1",
                    "volumeInfo": {
                      "title": "Dune",
                      "authors": ["Frank Herbert"],
                      "pageCount": 688,
                      "industryIdentifiers": [{"type": "ISBN_13", "identifier": "9780441172719"}],
                      "imageLinks": {"thumbnail": "javascript:alert(1)"}
                    }
                  }]
                }
                """);
        });

        var catalog = CreateCatalog(handler);
        var settings = CatalogSettings.CreateDefault(_clock.GetUtcNow());
        var config = new CatalogRuntimeConfig("hc-token", string.Empty, settings);

        var result = await catalog.SearchAsync(config, "Dune", genre: null, limit: 10, CancellationToken.None);

        await Assert.That(result.IsError).IsFalse();
        await Assert.That(result.Value.Count).IsEqualTo(1);
        await Assert.That(result.Value[0].Ref.Value).IsEqualTo("gb:gbVol1");
        await Assert.That(result.Value[0].Isbn13).IsEqualTo("9780441172719");
        await Assert.That(result.Value[0].CoverUrl).IsNull(); // non-HTTP javascript: URI rejected
    }

    [Test]
    public async Task Discover_hides_configured_genres_on_popular_and_annotates_existing_requests()
    {
        var db = await CreateContextAsync();
        var userId = UserId.New();
        var req = BookRequest.Create(BookRef.From("ol:OL1W"), "Space Novel", "Author A", EbookFormat.Epub, userId, true, _clock.GetUtcNow()).Value;
        db.Requests.Add(req);

        var catSettings = CatalogSettings.CreateDefault(_clock.GetUtcNow());
        catSettings.Update(null, null, "en", ["Science Fiction"], ["Romance"], 12, _clock.GetUtcNow());
        db.CatalogSettings.Add(catSettings);
        await db.SaveChangesAsync();

        using var http = new StubHttpMessageHandler(reqMsg =>
        {
            if (reqMsg.RequestUri!.AbsolutePath.Contains("trending", StringComparison.Ordinal))
            {
                return JsonResponse("""
                    {
                      "works": [
                        {"key": "/works/OL1W", "title": "Space Novel", "author_name": ["Author A"], "subject": ["Science Fiction"]},
                        {"key": "/works/OL2W", "title": "Love Story", "author_name": ["Author B"], "subject": ["Romance"]}
                      ]
                    }
                    """);
            }

            return JsonResponse("""{"works": [], "docs": []}""");
        });

        var catalog = CreateCatalog(http);
        var library = CreateLibrary(http);
        var slice = new GetDiscoverRows.Handler(db, new PassThroughSecrets(), catalog, library, new LibraryPathOptions(_tempLibDir), _clock);

        var result = await slice.HandleAsync(new GetDiscoverRows.Request(), CancellationToken.None);

        await Assert.That(result.IsError).IsFalse();
        var popular = result.Value.Rows.First(static r => string.Equals(r.Id, "popular", StringComparison.Ordinal));
        await Assert.That(popular.Items.Count).IsEqualTo(1);
        await Assert.That(popular.Items[0].Title).IsEqualTo("Space Novel");
        await Assert.That(popular.Items[0].Status?.State).IsEqualTo("Searching");
    }

    private CompositeCatalogService CreateCatalog(HttpMessageHandler handler)
    {
        var factory = new SingleHandlerHttpClientFactory(handler);
        return new CompositeCatalogService(
            new HardcoverCatalogClient(factory, _clock),
            new OpenLibraryCatalogClient(factory),
            new GoogleBooksCatalogClient(factory),
            _cache);
    }

    private CompositeLibraryService CreateLibrary(HttpMessageHandler handler)
    {
        var factory = new SingleHandlerHttpClientFactory(handler);
        return new CompositeLibraryService(
            [
                new BookLoreLibraryClient(factory),
                new AudiobookshelfLibraryClient(factory),
                new KavitaLibraryClient(factory, _cache),
                new KomgaLibraryClient(factory),
                new CalibreWebLibraryClient(factory),
            ],
            _cache);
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
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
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

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
