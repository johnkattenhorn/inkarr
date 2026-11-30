using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Domain.Settings;
using Inkarr.Features.Catalog;
using Inkarr.Features.Settings;
using Inkarr.Infrastructure.Library;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class KomgaAndCalibreWebEndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-komga-cwa-api-{Guid.NewGuid():N}");
    private readonly StubRemoteLibraryHandler _stub = new();
    private readonly RemoteLibraryWebFactory _factory;

    public KomgaAndCalibreWebEndpointsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _factory = new RemoteLibraryWebFactory(_tempDir, _stub);
    }

    [Test]
    public async Task Komga_supports_api_key_pagination_scan_and_book_deep_links()
    {
        using var owner = await SetupOwnerAsync();

        using var saveRes = await owner.PutAsJsonAsync(
            "/api/settings/library",
            new
            {
                provider = "Komga",
                serverAddress = "http://komga.test:25600",
                publicAddress = "https://komga.example.com",
                username = "",
                apiKey = "komga-secret-key-42",
                clearApiKey = false,
                libraryId = "lib-1",
            });
        await Assert.That(saveRes.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var getRes = await owner.GetAsync(new Uri("/api/settings/library", UriKind.Relative));
        var raw = await getRes.Content.ReadAsStringAsync();
        await Assert.That(raw).DoesNotContain("komga-secret-key-42");

        using var testRes = await owner.PostAsJsonAsync(
            "/api/settings/library/test",
            new
            {
                provider = "Komga",
                serverAddress = "http://komga.test:25600",
                publicAddress = "https://komga.example.com",
                username = "",
                apiKey = (string?)null,
                libraryId = "lib-1",
            });
        await Assert.That(testRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var tested = await testRes.Content.ReadFromJsonAsync<TestLibraryConnection.Response>(JsonOptions);
        await Assert.That(tested!.Result.Provider).IsEqualTo("Komga");
        await Assert.That(tested.Result.ItemCount).IsEqualTo(2);
        await Assert.That(_stub.SawKomgaApiKeyHeader).IsTrue();

        using var detailRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W", UriKind.Relative));
        var detail = await detailRes.Content.ReadFromJsonAsync<GetBookDetail.Response>(JsonOptions);
        await Assert.That(detail!.Book.Status!.State).IsEqualTo("Available");
        await Assert.That(detail.Book.Status.LibraryProvider).IsEqualTo("Komga");
        await Assert.That(detail.Book.Status.ReadLink).IsEqualTo("https://komga.example.com/book/book-dune-99");

        var libraryService = _factory.Services.GetRequiredService<ILibraryService>();
        var settings = LibrarySettings.CreateDefault(DateTimeOffset.UtcNow);
        settings.Update("Komga", "http://komga.test:25600", "https://komga.example.com", null, "lib-1", DateTimeOffset.UtcNow);
        await libraryService.TriggerScanAsync(new LibraryRuntimeConfig("komga-secret-key-42", _tempDir, settings), CancellationToken.None);
        await Assert.That(_stub.KomgaScanCalls).IsEqualTo(1);
    }

    [Test]
    public async Task CalibreWeb_parses_paginated_opds_with_basic_auth_and_rejects_xxe_dtd()
    {
        using var owner = await SetupOwnerAsync();

        using var saveRes = await owner.PutAsJsonAsync(
            "/api/settings/library",
            new
            {
                provider = "CalibreWeb",
                serverAddress = "http://cwa.test:8083",
                publicAddress = "https://books.example.com",
                username = "reader",
                apiKey = "cwa-secret-pass-77",
                clearApiKey = false,
                libraryId = "",
            });
        await Assert.That(saveRes.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var getRes = await owner.GetAsync(new Uri("/api/settings/library", UriKind.Relative));
        var raw = await getRes.Content.ReadAsStringAsync();
        await Assert.That(raw).DoesNotContain("cwa-secret-pass-77");
        var parsed = JsonSerializer.Deserialize<GetLibrarySettings.Response>(raw, JsonOptions);
        await Assert.That(parsed!.Username).IsEqualTo("reader");

        using var testRes = await owner.PostAsJsonAsync(
            "/api/settings/library/test",
            new
            {
                provider = "CalibreWeb",
                serverAddress = "http://cwa.test:8083",
                publicAddress = "https://books.example.com",
                username = "reader",
                apiKey = (string?)null,
                libraryId = "",
            });
        await Assert.That(testRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var tested = await testRes.Content.ReadFromJsonAsync<TestLibraryConnection.Response>(JsonOptions);
        await Assert.That(tested!.Result.Provider).IsEqualTo("CalibreWeb");
        await Assert.That(tested.Result.ItemCount).IsEqualTo(2);
        await Assert.That(_stub.SawCwaBasicAuth).IsTrue();

        using var detailRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W", UriKind.Relative));
        var detail = await detailRes.Content.ReadFromJsonAsync<GetBookDetail.Response>(JsonOptions);
        await Assert.That(detail!.Book.Status!.State).IsEqualTo("Available");
        await Assert.That(detail.Book.Status.LibraryProvider).IsEqualTo("CalibreWeb");
        await Assert.That(detail.Book.Status.ReadLink).IsEqualTo("https://books.example.com/book/314");
    }

    [Test]
    public async Task CalibreWeb_rejects_xxe_dtd_in_opds_xml()
    {
        using var owner = await SetupOwnerAsync();
        _stub.ReturnDtdXml = true;

        using var xxeTest = await owner.PostAsJsonAsync(
            "/api/settings/library/test",
            new
            {
                provider = "CalibreWeb",
                serverAddress = "http://cwa.test:8083",
                publicAddress = "https://books.example.com",
                username = "reader",
                apiKey = "cwa-secret-pass-77",
                libraryId = "",
            });
        await Assert.That(xxeTest.StatusCode).IsEqualTo(HttpStatusCode.InternalServerError);
        var xxeBody = await xxeTest.Content.ReadAsStringAsync();
        await Assert.That(xxeBody).Contains("calibreweb.invalid_xml");
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        _stub.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private async Task<HttpClient> SetupOwnerAsync()
    {
        var owner = _factory.CreateClient();
        using var setup = await owner.PostAsJsonAsync(
            "/api/auth/setup",
            new { username = "owner", email = "owner@example.com", password = "OwnerPassword123!" });
        await Assert.That(setup.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return owner;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new JsonStringEnumConverter());
        return opts;
    }

    private sealed class RemoteLibraryWebFactory(string tempDir, HttpMessageHandler stub) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", Path.Combine(tempDir, "ebooks"));
            builder.ConfigureServices(services =>
            {
                services.ConfigureHttpClientDefaults(b =>
                    b.ConfigurePrimaryHttpMessageHandler(() => stub));
            });
        }
    }

    private sealed class StubRemoteLibraryHandler : HttpMessageHandler
    {
        public bool SawKomgaApiKeyHeader { get; private set; }
        public int KomgaScanCalls { get; private set; }
        public bool SawCwaBasicAuth { get; private set; }
        public bool ReturnDtdXml { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.Host.Contains("openlibrary.org", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleOpenLibrary(uri));
            }

            if (string.Equals(uri.Host, "komga.test", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleKomga(request, uri));
            }

            if (string.Equals(uri.Host, "cwa.test", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleCalibreWeb(request, uri));
            }

            return Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}"));
        }

        private static HttpResponseMessage HandleOpenLibrary(Uri uri)
        {
            if (uri.AbsolutePath.Contains("OL2W", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """
                    {"key":"/works/OL2W","title":"Dune","authors":[{"author":{"key":"/authors/OL2A"}}]}
                    """);
            }

            if (uri.AbsolutePath.Contains("OL2A", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """{"name":"Frank Herbert"}""");
            }

            return JsonResponse(HttpStatusCode.OK, """{"entries":[]}""");
        }

        private HttpResponseMessage HandleKomga(HttpRequestMessage request, Uri uri)
        {
            if (request.Headers.TryGetValues("X-API-Key", out var vals)
                && vals.Contains("komga-secret-key-42", StringComparer.Ordinal))
            {
                SawKomgaApiKeyHeader = true;
            }

            if (string.Equals(uri.AbsolutePath, "/api/v1/books", StringComparison.Ordinal))
            {
                if (uri.Query.Contains("page=0", StringComparison.Ordinal))
                {
                    return JsonResponse(HttpStatusCode.OK, """
                        {"content":[{"id":"book-1","name":"Foundation","url":"/books/Foundation.epub","metadata":{"title":"Foundation","authors":[{"name":"Isaac Asimov"}]}}],"last":false,"totalPages":2}
                        """);
                }

                return JsonResponse(HttpStatusCode.OK, """
                    {"content":[{"id":"book-dune-99","name":"Dune","url":"/books/Dune.epub","metadata":{"title":"Dune","isbn":"9780441172719","authors":[{"name":"Frank Herbert"}]}}],"last":true,"totalPages":2}
                    """);
            }

            if (uri.AbsolutePath.EndsWith("/scan", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                KomgaScanCalls++;
                return new HttpResponseMessage(HttpStatusCode.Accepted);
            }

            return JsonResponse(HttpStatusCode.NotFound, """{"error":"not_found"}""");
        }

        private HttpResponseMessage HandleCalibreWeb(HttpRequestMessage request, Uri uri)
        {
            if (request.Headers.Authorization is { Parameter: { } basicParam }
                && string.Equals(request.Headers.Authorization.Scheme, "Basic", StringComparison.OrdinalIgnoreCase))
            {
                var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(basicParam));
                if (string.Equals(decoded, "reader:cwa-secret-pass-77", StringComparison.Ordinal))
                {
                    SawCwaBasicAuth = true;
                }
            }

            if (ReturnDtdXml)
            {
                const string dtdXml = """
                    <?xml version="1.0"?>
                    <!DOCTYPE feed [<!ENTITY xxe SYSTEM "file:///etc/passwd">]>
                    <feed xmlns="http://www.w3.org/2005/Atom"><title>&xxe;</title></feed>
                    """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(dtdXml, Encoding.UTF8, "application/atom+xml"),
                };
            }

            if (uri.Query.Contains("offset=1", StringComparison.Ordinal))
            {
                const string page2 = """
                    <?xml version="1.0" encoding="utf-8"?>
                    <feed xmlns="http://www.w3.org/2005/Atom" xmlns:dc="http://purl.org/dc/terms/">
                      <entry>
                        <id>urn:uuid:dune-314</id>
                        <title>Dune</title>
                        <author><name>Frank Herbert</name></author>
                        <dc:identifier>urn:isbn:9780441172719</dc:identifier>
                        <link rel="http://opds-spec.org/acquisition" href="/opds/download/314/epub/" type="application/epub+zip" />
                      </entry>
                    </feed>
                    """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(page2, Encoding.UTF8, "application/atom+xml"),
                };
            }

            const string page1 = """
                <?xml version="1.0" encoding="utf-8"?>
                <feed xmlns="http://www.w3.org/2005/Atom">
                  <link rel="next" href="/opds/books?offset=1" />
                  <entry>
                    <id>urn:uuid:foundation-101</id>
                    <title>Foundation</title>
                    <author><name>Isaac Asimov</name></author>
                    <link rel="http://opds-spec.org/acquisition" href="/opds/download/101/epub/" type="application/epub+zip" />
                  </entry>
                </feed>
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(page1, Encoding.UTF8, "application/atom+xml"),
            };
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
