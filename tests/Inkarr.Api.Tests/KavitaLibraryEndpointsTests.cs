using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Features.Catalog;
using Inkarr.Features.Settings;
using Inkarr.Infrastructure.Library;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class KavitaLibraryEndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-kavita-api-{Guid.NewGuid():N}");
    private readonly StubKavitaHandler _stub = new();
    private readonly KavitaWebFactory _factory;

    public KavitaLibraryEndpointsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _factory = new KavitaWebFactory(_tempDir, _stub);
    }

    [Test]
    public async Task Kavita_settings_mask_api_key_test_connection_refresh_expired_jwt_and_provide_read_deep_link()
    {
        using var owner = await SetupOwnerAsync();

        using var saveRes = await owner.PutAsJsonAsync(
            "/api/settings/library",
            new
            {
                provider = "Kavita",
                serverAddress = "http://kavita.test:5000",
                publicAddress = "https://kavita.khn.family",
                apiKey = "kavita-super-secret-key-99",
                clearApiKey = false,
                libraryId = "",
            });
        await Assert.That(saveRes.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var getRes = await owner.GetAsync(new Uri("/api/settings/library", UriKind.Relative));
        var raw = await getRes.Content.ReadAsStringAsync();
        await Assert.That(raw).DoesNotContain("kavita-super-secret-key-99");
        var parsed = JsonSerializer.Deserialize<GetLibrarySettings.Response>(raw, JsonOptions);
        await Assert.That(parsed!.Provider).IsEqualTo("Kavita");
        await Assert.That(parsed.HasApiKey).IsTrue();

        using var testRes = await owner.PostAsJsonAsync(
            "/api/settings/library/test",
            new
            {
                provider = "Kavita",
                serverAddress = "http://kavita.test:5000",
                publicAddress = "https://kavita.khn.family",
                apiKey = (string?)null,
                libraryId = "",
            });
        await Assert.That(testRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var tested = await testRes.Content.ReadFromJsonAsync<TestLibraryConnection.Response>(JsonOptions);
        await Assert.That(tested!.Result.Provider).IsEqualTo("Kavita");
        await Assert.That(tested.Result.ItemCount).IsEqualTo(1);

        // Force 401 on the next series fetch to prove JWT refresh works transparently.
        _stub.FailNextSeriesWithUnauthorized = true;
        var libraryService = _factory.Services.GetRequiredService<ILibraryService>();
        libraryService.InvalidateCache();

        using var detailRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W", UriKind.Relative));
        await Assert.That(detailRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var detail = await detailRes.Content.ReadFromJsonAsync<GetBookDetail.Response>(JsonOptions);
        await Assert.That(detail!.Book.Status).IsNotNull();
        await Assert.That(detail.Book.Status!.State).IsEqualTo("Available");
        await Assert.That(detail.Book.Status.LibraryProvider).IsEqualTo("Kavita");
        await Assert.That(detail.Book.Status.ReadLink).IsEqualTo("https://kavita.khn.family/library/7/series/42");
        await Assert.That(_stub.AuthCalls).IsGreaterThanOrEqualTo(2);
    }

    [Test]
    public async Task Kavita_rejects_invalid_url_and_bad_api_key_and_triggers_library_scan()
    {
        using var owner = await SetupOwnerAsync();

        using var badUrl = await owner.PutAsJsonAsync(
            "/api/settings/library",
            new
            {
                provider = "Kavita",
                serverAddress = "ftp://kavita.test",
                publicAddress = "",
                apiKey = "key",
                clearApiKey = false,
                libraryId = "7",
            });
        await Assert.That(badUrl.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        _stub.RejectApiKey = true;
        using var badKey = await owner.PostAsJsonAsync(
            "/api/settings/library/test",
            new
            {
                provider = "Kavita",
                serverAddress = "http://kavita.test:5000",
                publicAddress = "",
                apiKey = "wrong-key",
                libraryId = "7",
            });
        await Assert.That(badKey.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        _stub.RejectApiKey = false;
        var libraryService = _factory.Services.GetRequiredService<ILibraryService>();
        var settings = Inkarr.Domain.Settings.LibrarySettings.CreateDefault(DateTimeOffset.UtcNow);
        settings.Update("Kavita", "http://kavita.test:5000", "https://kavita.khn.family", null, "7", DateTimeOffset.UtcNow);
        await libraryService.TriggerScanAsync(new LibraryRuntimeConfig("valid-key", _tempDir, settings), CancellationToken.None);
        await Assert.That(_stub.ScanCalls).IsEqualTo(1);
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

    private sealed class KavitaWebFactory(string tempDir, HttpMessageHandler stub) : WebApplicationFactory<Program>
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

    private sealed class StubKavitaHandler : HttpMessageHandler
    {
        public int AuthCalls { get; private set; }
        public int ScanCalls { get; private set; }
        public bool FailNextSeriesWithUnauthorized { get; set; }
        public bool RejectApiKey { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.Host.Contains("openlibrary.org", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleOpenLibrary(uri));
            }

            if (string.Equals(uri.Host, "kavita.test", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleKavita(request, uri));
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

        private HttpResponseMessage HandleKavita(HttpRequestMessage request, Uri uri)
        {
            if (string.Equals(uri.AbsolutePath, "/api/Plugin/authenticate", StringComparison.OrdinalIgnoreCase))
            {
                AuthCalls++;
                if (RejectApiKey)
                {
                    return JsonResponse(HttpStatusCode.Unauthorized, """{"error":"invalid_key"}""");
                }

                return JsonResponse(HttpStatusCode.OK, $$"""{"token":"jwt-token-{{AuthCalls}}"}""");
            }

            if (string.Equals(uri.AbsolutePath, "/api/Library/libraries", StringComparison.OrdinalIgnoreCase))
            {
                return JsonResponse(HttpStatusCode.OK, """
                    [{"id":3,"name":"Comics","type":1},{"id":7,"name":"eBooks","type":2}]
                    """);
            }

            if (string.Equals(uri.AbsolutePath, "/api/Series/all-v2", StringComparison.OrdinalIgnoreCase))
            {
                if (FailNextSeriesWithUnauthorized)
                {
                    FailNextSeriesWithUnauthorized = false;
                    return JsonResponse(HttpStatusCode.Unauthorized, """{"error":"expired"}""");
                }

                return JsonResponse(HttpStatusCode.OK, """
                    [{"id":42,"name":"Dune","libraryId":7,"folderPath":"/books/Frank Herbert/Dune","metadata":{"writers":[{"name":"Frank Herbert"}],"isbn":"9780441172719"}}]
                    """);
            }

            if (string.Equals(uri.AbsolutePath, "/api/Library/scan", StringComparison.OrdinalIgnoreCase)
                && request.Method == HttpMethod.Post)
            {
                ScanCalls++;
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            return JsonResponse(HttpStatusCode.NotFound, """{"error":"not_found"}""");
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
