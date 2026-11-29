using System.Net;
using System.Net.Http.Json;
using System.Text;
using Inkarr.Features.Catalog;
using Inkarr.Features.Settings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class CatalogEndpointsTests : IAsyncDisposable
{
    private static readonly string[] TestGenres = ["Science Fiction"];
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-cat-api-{Guid.NewGuid():N}");
    private readonly CatalogWebFactory _factory;

    public CatalogEndpointsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _factory = new CatalogWebFactory(_tempDir);
    }

    [Test]
    public async Task Catalog_requires_auth_and_returns_search_results_and_masks_tokens()
    {
        using var anon = _factory.CreateClient();
        using var unauth = await anon.GetAsync(new Uri("/api/catalog/discover", UriKind.Relative));
        await Assert.That(unauth.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        using var owner = _factory.CreateClient();
        using var setup = await owner.PostAsJsonAsync(
            "/api/auth/setup",
            new { username = "owner", email = "owner@example.com", password = "OwnerPassword123!" });
        await Assert.That(setup.StatusCode).IsEqualTo(HttpStatusCode.OK);

        const string secretToken = "hc-secret-token-xyz-987";
        using var saveCfg = await owner.PutAsJsonAsync(
            "/api/settings/catalog",
            new
            {
                hardcoverToken = secretToken,
                clearHardcoverToken = false,
                googleBooksApiKey = (string?)null,
                clearGoogleBooksApiKey = false,
                contentLanguage = "en",
                discoverGenres = TestGenres,
                hiddenGenres = Array.Empty<string>(),
                rowItems = 15,
            });
        await Assert.That(saveCfg.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var readCfg = await owner.GetAsync(new Uri("/api/settings/catalog", UriKind.Relative));
        var rawCfg = await readCfg.Content.ReadAsStringAsync();
        await Assert.That(rawCfg).DoesNotContain(secretToken);
        var parsedCfg = await readCfg.Content.ReadFromJsonAsync<GetCatalogSettings.Response>();
        await Assert.That(parsedCfg!.HasHardcoverToken).IsTrue(); // asserted 200 JSON

        var search = await owner.GetFromJsonAsync<SearchBooks.Response>("/api/catalog/search?q=hail");
        await Assert.That(search).IsNotNull();
        await Assert.That(search!.Items.Count).IsEqualTo(1); // asserted non-null above
        await Assert.That(search.Items[0].Ref.Value).IsEqualTo("hc:427390");
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class CatalogWebFactory(string tempDir) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", Path.Combine(tempDir, "ebooks"));
            builder.ConfigureServices(static services =>
            {
                services.ConfigureHttpClientDefaults(static b =>
                    b.ConfigurePrimaryHttpMessageHandler(static () => new FakeCatalogHttpHandler()));
            });
        }
    }

    private sealed class FakeCatalogHttpHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            const string hcSearch = """
                {
                  "data": {
                    "search": {
                      "results": {
                        "hits": [{
                          "document": {
                            "id": "427390",
                            "title": "Project Hail Mary",
                            "author_names": ["Andy Weir"],
                            "pages": 496,
                            "release_year": 2021,
                            "isbns": ["9780593135204"]
                          }
                        }]
                      }
                    }
                  }
                }
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(hcSearch, Encoding.UTF8, "application/json"),
            });
        }
    }
}
