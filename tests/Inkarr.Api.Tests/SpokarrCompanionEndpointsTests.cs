using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Features.Catalog;
using Inkarr.Features.Invites;
using Inkarr.Features.Settings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class SpokarrCompanionEndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-spokarr-api-{Guid.NewGuid():N}");
    private readonly StubSpokarrHandler _stub = new();
    private readonly SpokarrWebFactory _factory;

    public SpokarrCompanionEndpointsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _factory = new SpokarrWebFactory(_tempDir, _stub);
    }

    [Test]
    public async Task Spokarr_settings_mask_password_test_connection_and_lookup_available_audiobook()
    {
        using var owner = await SetupOwnerAsync();

        using var disabledRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL1W/audiobook", UriKind.Relative));
        var disabledBody = await disabledRes.Content.ReadFromJsonAsync<GetBookAudiobookStatus.Response>(JsonOptions);
        await Assert.That(disabledBody!.Enabled).IsFalse();
        await Assert.That(disabledBody.State).IsEqualTo("disabled");

        await ConfigureLibraryAndSpokarrAsync(owner, allowMemberRequests: true);

        using var getSpokarr = await owner.GetAsync(new Uri("/api/settings/spokarr", UriKind.Relative));
        var rawSettings = await getSpokarr.Content.ReadAsStringAsync();
        await Assert.That(rawSettings).DoesNotContain("SuperSecretSpokarrPass!99");
        var parsedSettings = JsonSerializer.Deserialize<GetSpokarrSettings.Response>(rawSettings, JsonOptions);
        await Assert.That(parsedSettings!.HasPassword).IsTrue();

        using var testRes = await owner.PostAsJsonAsync(
            "/api/settings/spokarr/test",
            new { serverAddress = "http://spokarr.test:5057", publicAddress = "https://spokarr.khn.family", username = "inkarr-bot", password = (string?)null });
        await Assert.That(testRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var tested = await testRes.Content.ReadFromJsonAsync<TestSpokarrConnection.Response>(JsonOptions);
        await Assert.That(tested!.Result.Version).IsEqualTo("0.14.0");

        _stub.MarkAvailable = true;
        using var availLookup = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W/audiobook", UriKind.Relative));
        var availBody = await availLookup.Content.ReadFromJsonAsync<GetBookAudiobookStatus.Response>(JsonOptions);
        await Assert.That(availBody!.State).IsEqualTo("available");
        await Assert.That(availBody.Match!.ListenLink).IsEqualTo("https://audiobookshelf.khn.family/item/abs-item-42");
    }

    [Test]
    public async Task Spokarr_lookup_refreshes_session_enforces_member_rbac_and_invalidates_cache_on_request()
    {
        using var owner = await SetupOwnerAsync();
        await ConfigureLibraryAndSpokarrAsync(owner, allowMemberRequests: false);

        _stub.FailFirstSearchWithUnauthorized = true;
        using var lookupRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL1W/audiobook", UriKind.Relative));
        await Assert.That(lookupRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var lookup = await lookupRes.Content.ReadFromJsonAsync<GetBookAudiobookStatus.Response>(JsonOptions);
        await Assert.That(lookup!.State).IsEqualTo("requestable");
        await Assert.That(lookup.CanRequest).IsTrue();
        await Assert.That(lookup.Match!.Asin).IsEqualTo("B002V5D123");
        await Assert.That(lookup.Match.SpokarrLink).IsEqualTo("https://spokarr.khn.family/#/book/B002V5D123");

        using var member = await InviteMemberAsync(owner);
        using var memberReq = await member.PostAsJsonAsync("/api/catalog/books/ol%3AOL1W/audiobook/request", new { asin = "B002V5D123" });
        await Assert.That(memberReq.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        using var ownerReq = await owner.PostAsJsonAsync("/api/catalog/books/ol%3AOL1W/audiobook/request", new { asin = "B002V5D123" });
        await Assert.That(ownerReq.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var reqBody = await ownerReq.Content.ReadFromJsonAsync<RequestBookAudiobook.Response>(JsonOptions);
        await Assert.That(reqBody!.Status).IsEqualTo("approved");

        using var afterReq = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL1W/audiobook", UriKind.Relative));
        var afterBody = await afterReq.Content.ReadFromJsonAsync<GetBookAudiobookStatus.Response>(JsonOptions);
        await Assert.That(afterBody!.State).IsEqualTo("requested");
    }

    [Test]
    public async Task Spokarr_test_rejects_bad_url_enforces_admin_rbac_and_degrades_on_non_json_response()
    {
        using var owner = await SetupOwnerAsync();
        await ConfigureLibraryAndSpokarrAsync(owner, allowMemberRequests: true);

        using var badTest = await owner.PostAsJsonAsync(
            "/api/settings/spokarr/test",
            new { serverAddress = "ftp://spokarr.test", publicAddress = "", username = "inkarr-bot", password = "pw" });
        await Assert.That(badTest.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        using var member = await InviteMemberAsync(owner);
        using var memberSettings = await member.GetAsync(new Uri("/api/settings/spokarr", UriKind.Relative));
        await Assert.That(memberSettings.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        _stub.ReturnHtmlOnSearch = true;
        using var lookupRes = await owner.GetAsync(new Uri("/api/catalog/books/ol%3AOL2W/audiobook", UriKind.Relative));
        await Assert.That(lookupRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var lookup = await lookupRes.Content.ReadFromJsonAsync<GetBookAudiobookStatus.Response>(JsonOptions);
        await Assert.That(lookup!.State).IsEqualTo("unavailable");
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

    private async Task<HttpClient> InviteMemberAsync(HttpClient owner)
    {
        using var invRes = await owner.PostAsJsonAsync("/api/invites", new { label = "Reader", expiresInDays = 7, maxUses = 1 });
        var invite = await invRes.Content.ReadFromJsonAsync<CreateInvite.Response>(JsonOptions);
        var member = _factory.CreateClient();
        using var redeem = await member.PostAsJsonAsync(
            $"/api/invites/public/{invite!.Token}/redeem",
            new { username = "reader", email = "reader@example.com", password = "ReaderPassword123!" });
        await Assert.That(redeem.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return member;
    }

    private static async Task ConfigureLibraryAndSpokarrAsync(HttpClient owner, bool allowMemberRequests)
    {
        using var saveLib = await owner.PutAsJsonAsync(
            "/api/settings/library",
            new
            {
                provider = "Audiobookshelf",
                serverAddress = "http://audiobookshelf:80",
                publicAddress = "https://audiobookshelf.khn.family",
                apiKey = "abs-key",
                clearApiKey = false,
                libraryId = "lib-ebooks",
            });
        await Assert.That(saveLib.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var saveSpokarr = await owner.PutAsJsonAsync(
            "/api/settings/spokarr",
            new
            {
                enabled = true,
                serverAddress = "http://spokarr.test:5057",
                publicAddress = "https://spokarr.khn.family",
                username = "inkarr-bot",
                password = "SuperSecretSpokarrPass!99",
                clearPassword = false,
                allowMemberRequests,
            });
        await Assert.That(saveSpokarr.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new JsonStringEnumConverter());
        return opts;
    }

    private sealed class SpokarrWebFactory(string tempDir, HttpMessageHandler stub) : WebApplicationFactory<Program>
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

    private sealed class StubSpokarrHandler : HttpMessageHandler
    {
        private bool _requested;
        public bool FailFirstSearchWithUnauthorized { get; set; }
        public bool MarkAvailable { get; set; }
        public bool ReturnHtmlOnSearch { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.Host.Contains("openlibrary.org", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleOpenLibrary(uri));
            }

            if (string.Equals(uri.Host, "spokarr.test", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleSpokarr(request, uri));
            }

            return Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}"));
        }

        private static HttpResponseMessage HandleOpenLibrary(Uri uri)
        {
            if (uri.AbsolutePath.Contains("OL1W", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """
                    {"key":"/works/OL1W","title":"The Hitchhiker's Guide to the Galaxy","authors":[{"author":{"key":"/authors/OL1A"}}]}
                    """);
            }

            if (uri.AbsolutePath.Contains("OL2W", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """
                    {"key":"/works/OL2W","title":"Dune","authors":[{"author":{"key":"/authors/OL2A"}}]}
                    """);
            }

            if (uri.AbsolutePath.Contains("OL1A", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """{"name":"Douglas Adams"}""");
            }

            if (uri.AbsolutePath.Contains("OL2A", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """{"name":"Frank Herbert"}""");
            }

            return JsonResponse(HttpStatusCode.OK, """{"entries":[]}""");
        }

        private HttpResponseMessage HandleSpokarr(HttpRequestMessage request, Uri uri)
        {
            if (string.Equals(uri.AbsolutePath, "/api/health", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """{"ok":true,"version":"0.14.0"}""");
            }

            if (string.Equals(uri.AbsolutePath, "/api/auth/login", StringComparison.Ordinal))
            {
                var res = JsonResponse(HttpStatusCode.OK, """{"user":{"username":"inkarr-bot","role":"admin"}}""");
                res.Headers.Add("Set-Cookie", "spokarr_session=stub-cookie-123; HttpOnly; Path=/");
                return res;
            }

            if (string.Equals(uri.AbsolutePath, "/api/search", StringComparison.Ordinal))
            {
                if (FailFirstSearchWithUnauthorized)
                {
                    FailFirstSearchWithUnauthorized = false;
                    return JsonResponse(HttpStatusCode.Unauthorized, """{"error":"unauthorized"}""");
                }

                if (ReturnHtmlOnSearch)
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("<html><body>SSO Login</body></html>", Encoding.UTF8, "text/html"),
                    };
                }

                if (MarkAvailable && uri.Query.Contains("Dune", StringComparison.OrdinalIgnoreCase))
                {
                    return JsonResponse(HttpStatusCode.OK, """
                        [{"asin":"B000000002","title":"Dune","authors":["Frank Herbert"],"narrators":["Scott Brick"],"minutes":1262,"abridged":false,"status":{"state":"available","absId":"abs-item-42"}}]
                        """);
                }

                var statusJson = _requested ? """{"state":"approved","progress":0,"requestId":"req-1"}""" : "null";
                return JsonResponse(HttpStatusCode.OK, $$"""
                    [{"asin":"B002V5D123","title":"The Hitchhiker's Guide to the Galaxy","authors":["Douglas Adams"],"narrators":["Stephen Fry"],"minutes":351,"abridged":false,"status":{{statusJson}}}]
                    """);
            }

            if (string.Equals(uri.AbsolutePath, "/api/requests", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                _requested = true;
                return JsonResponse(HttpStatusCode.OK, """{"id":"req-1","asin":"B002V5D123","status":"approved"}""");
            }

            return JsonResponse(HttpStatusCode.NotFound, """{"error":"not_found"}""");
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
