using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Features.Catalog;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class UniversalDownloadEndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-dl-api-{Guid.NewGuid():N}");
    private readonly string _libraryDir;
    private readonly StubCatalogAndKavitaHandler _stub = new();
    private readonly DownloadWebFactory _factory;

    public UniversalDownloadEndpointsTests()
    {
        _libraryDir = Path.Combine(_tempDir, "ebooks");
        Directory.CreateDirectory(_libraryDir);
        _factory = new DownloadWebFactory(_tempDir, _libraryDir, _stub);
    }

    [Test]
    public async Task Owned_local_book_without_request_is_downloadable_with_clean_filename_and_epub_mime()
    {
        var epubDir = Path.Combine(_libraryDir, "Frank Herbert", "Dune");
        Directory.CreateDirectory(epubDir);
        var epubBytes = "PK\x03\x04fake-epub-bytes"u8.ToArray();
        await File.WriteAllBytesAsync(Path.Combine(epubDir, "Dune.epub"), epubBytes);

        using var anon = _factory.CreateClient();
        using var unauth = await anon.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W/download", UriKind.Relative));
        await Assert.That(unauth.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        using var owner = await SetupOwnerAsync();

        using var detailRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W", UriKind.Relative));
        await Assert.That(detailRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var detail = await detailRes.Content.ReadFromJsonAsync<GetBookDetail.Response>(JsonOptions);
        await Assert.That(detail!.Book.Status).IsNotNull();
        await Assert.That(detail.Book.Status!.State).IsEqualTo("Available");
        await Assert.That(detail.Book.Status.RequestId).IsNull();
        await Assert.That(detail.Book.Status.CanDownload).IsTrue();
        await Assert.That(detail.Book.Status.DownloadFormat).IsEqualTo("EPUB");

        using var dlRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W/download", UriKind.Relative));
        await Assert.That(dlRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(dlRes.Content.Headers.ContentType?.MediaType).IsEqualTo("application/epub+zip");
        await Assert.That(dlRes.Content.Headers.ContentDisposition?.FileNameStar ?? dlRes.Content.Headers.ContentDisposition?.FileName)
            .Contains("Dune - Frank Herbert.epub");
        await Assert.That(dlRes.Headers.AcceptRanges).Contains("bytes");
        var downloaded = await dlRes.Content.ReadAsByteArrayAsync();
        await Assert.That(downloaded).IsEquivalentTo(epubBytes);
    }

    [Test]
    public async Task Remote_library_adapter_falls_back_to_local_mounted_ebook_and_blocks_outside_paths()
    {
        using var owner = await SetupOwnerAsync();

        using var saveKavita = await owner.PutAsJsonAsync(
            "/api/settings/library",
            new
            {
                provider = "Kavita",
                serverAddress = "http://kavita.test:5000",
                publicAddress = "https://kavita.example.com",
                username = "",
                apiKey = "kavita-key",
                clearApiKey = false,
                libraryId = "7",
            });
        await Assert.That(saveKavita.StatusCode).IsEqualTo(HttpStatusCode.OK);

        // Put an eBook OUTSIDE _libraryDir to prove remote container paths cannot escape LibraryDir.
        var outsideFile = Path.Combine(_tempDir, "Dune.epub");
        await File.WriteAllBytesAsync(outsideFile, "outside-secret"u8.ToArray());
        _stub.RemoteFolderPath = outsideFile;

        using var missingRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W/download", UriKind.Relative));
        await Assert.That(missingRes.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // Now place the book inside Inkarr's mounted _libraryDir: fallback local scan finds and serves it.
        var mountedDir = Path.Combine(_libraryDir, "Frank Herbert", "Dune");
        Directory.CreateDirectory(mountedDir);
        var mountedBytes = "mounted-epub-content"u8.ToArray();
        await File.WriteAllBytesAsync(Path.Combine(mountedDir, "Dune.epub"), mountedBytes);

        using var detailRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W", UriKind.Relative));
        var detail = await detailRes.Content.ReadFromJsonAsync<GetBookDetail.Response>(JsonOptions);
        await Assert.That(detail!.Book.Status!.ReadLink).IsEqualTo("https://kavita.example.com/library/7/series/42");
        await Assert.That(detail.Book.Status.CanDownload).IsTrue();
        await Assert.That(detail.Book.Status.DownloadFormat).IsEqualTo("EPUB");

        using var dlRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W/download", UriKind.Relative));
        await Assert.That(dlRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var bytes = await dlRes.Content.ReadAsByteArrayAsync();
        await Assert.That(bytes).IsEquivalentTo(mountedBytes);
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

    private sealed class DownloadWebFactory(string tempDir, string libraryDir, HttpMessageHandler stub) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", libraryDir);
            builder.ConfigureServices(services =>
            {
                services.ConfigureHttpClientDefaults(b =>
                    b.ConfigurePrimaryHttpMessageHandler(() => stub));
            });
        }
    }

    private sealed class StubCatalogAndKavitaHandler : HttpMessageHandler
    {
        public string RemoteFolderPath { get; set; } = "/remote-container/Frank Herbert/Dune.epub";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.Host.Contains("openlibrary.org", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleOpenLibrary(uri));
            }

            if (string.Equals(uri.Host, "kavita.test", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleKavita(uri));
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

        private HttpResponseMessage HandleKavita(Uri uri)
        {
            if (string.Equals(uri.AbsolutePath, "/api/Plugin/authenticate", StringComparison.OrdinalIgnoreCase))
            {
                return JsonResponse(HttpStatusCode.OK, """{"token":"jwt-dl-1"}""");
            }

            if (string.Equals(uri.AbsolutePath, "/api/Series/all-v2", StringComparison.OrdinalIgnoreCase))
            {
                var body = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        id = 42,
                        name = "Dune",
                        libraryId = 7,
                        folderPath = RemoteFolderPath,
                        metadata = new { writers = new[] { new { name = "Frank Herbert" } } },
                    },
                });
                return JsonResponse(HttpStatusCode.OK, body);
            }

            return JsonResponse(HttpStatusCode.NotFound, """{"error":"not_found"}""");
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
