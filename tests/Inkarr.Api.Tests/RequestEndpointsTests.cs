using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;
using Inkarr.Features.Invites;
using Inkarr.Features.Requests;
using Inkarr.Features.Settings;
using Inkarr.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class RequestEndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-req-api-{Guid.NewGuid():N}");
    private readonly string _libraryDir;
    private readonly RequestWebFactory _factory;

    public RequestEndpointsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _libraryDir = Path.Combine(_tempDir, "ebooks");
        Directory.CreateDirectory(_libraryDir);
        _factory = new RequestWebFactory(_tempDir, _libraryDir);
    }

    [Test]
    public async Task Member_cannot_approve_requests_owner_can_and_secrets_stay_masked()
    {
        using var owner = _factory.CreateClient();
        using var setup = await owner.PostAsJsonAsync(
            "/api/auth/setup",
            new { username = "owner", email = "owner@example.com", password = "OwnerPassword123!" });
        await Assert.That(setup.StatusCode).IsEqualTo(HttpStatusCode.OK);

        await VerifyMaskedIntegrationSettingsAsync(owner);

        using var invRes = await owner.PostAsJsonAsync(
            "/api/invites",
            new { label = "Reader", expiresInDays = 7, maxUses = 1 });
        var invite = await invRes.Content.ReadFromJsonAsync<CreateInvite.Response>(JsonOptions);

        using var member = _factory.CreateClient();
        using var redeem = await member.PostAsJsonAsync(
            $"/api/invites/public/{invite!.Token}/redeem",
            new { username = "reader", email = "reader@example.com", password = "ReaderPassword123!" });
        await Assert.That(redeem.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var createReq = await member.PostAsJsonAsync(
            "/api/requests",
            new { bookRef = "ol:OL123W", preferredFormat = "Epub" });
        await Assert.That(createReq.StatusCode).IsEqualTo(HttpStatusCode.Created);
        var created = await createReq.Content.ReadFromJsonAsync<CreateBookRequest.Response>(JsonOptions);
        await Assert.That(created!.Request.Status).IsEqualTo("Pending");

        var reqId = created.Request.Id.Value;

        using var memberApprove = await member.PostAsync(new Uri($"/api/requests/{reqId}/approve", UriKind.Relative), null);
        await Assert.That(memberApprove.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        using var ownerApprove = await owner.PostAsync(new Uri($"/api/requests/{reqId}/approve", UriKind.Relative), null);
        await Assert.That(ownerApprove.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var approved = await ownerApprove.Content.ReadFromJsonAsync<ApproveBookRequest.Response>(JsonOptions);
        await Assert.That(approved!.Request.Status).IsEqualTo("Searching");

        using var listRequests = await owner.GetAsync(new Uri("/api/requests", UriKind.Relative));
        await Assert.That(listRequests.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var listed = await listRequests.Content.ReadFromJsonAsync<ListBookRequests.Response>(JsonOptions);
        await Assert.That(listed!.Requests.Count).IsEqualTo(1);

        using var listInvites = await owner.GetAsync(new Uri("/api/invites", UriKind.Relative));
        await Assert.That(listInvites.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    private static async Task VerifyMaskedIntegrationSettingsAsync(HttpClient owner)
    {
        const string chaptarrSecret = "chaptarr-secret-api-key-999";
        using var saveChaptarr = await owner.PutAsJsonAsync(
            "/api/settings/chaptarr",
            new
            {
                enabled = false,
                serverAddress = "http://chaptarr.local:8787",
                apiKey = chaptarrSecret,
                clearApiKey = false,
                rootFolderPath = "/books",
                qualityProfileId = 1,
                metadataProfileId = 1,
                pathFrom = string.Empty,
                pathTo = string.Empty,
            });
        await Assert.That(saveChaptarr.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var getChaptarr = await owner.GetAsync(new Uri("/api/settings/chaptarr", UriKind.Relative));
        var rawChaptarr = await getChaptarr.Content.ReadAsStringAsync();
        await Assert.That(rawChaptarr).DoesNotContain(chaptarrSecret);
        var parsedChaptarr = await getChaptarr.Content.ReadFromJsonAsync<GetChaptarrSettings.Response>(JsonOptions);
        await Assert.That(parsedChaptarr!.HasApiKey).IsTrue();

        const string librarySecret = "booklore-secret-token-777";
        using var saveLib = await owner.PutAsJsonAsync(
            "/api/settings/library",
            new
            {
                provider = "BookLore",
                serverAddress = "http://booklore.local:6060",
                publicAddress = "https://books.example.com",
                apiKey = librarySecret,
                clearApiKey = false,
                libraryId = "1",
            });
        await Assert.That(saveLib.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var getLib = await owner.GetAsync(new Uri("/api/settings/library", UriKind.Relative));
        var rawLib = await getLib.Content.ReadAsStringAsync();
        await Assert.That(rawLib).DoesNotContain(librarySecret);
    }

    [Test]
    public async Task Available_request_streams_ebook_file_within_library_directory()
    {
        using var owner = _factory.CreateClient();
        using var setup = await owner.PostAsJsonAsync(
            "/api/auth/setup",
            new { username = "owner", email = "owner@example.com", password = "OwnerPassword123!" });
        await Assert.That(setup.StatusCode).IsEqualTo(HttpStatusCode.OK);

        var epubPath = Path.Combine(_libraryDir, "Dune.epub");
        var payload = "EPUB-BINARY-BYTES"u8.ToArray();
        await File.WriteAllBytesAsync(epubPath, payload);

        RequestId seededId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InkarrDbContext>();
            var req = BookRequest.Create(BookRef.From("ol:OL999W"), "Dune", "Frank Herbert", EbookFormat.Epub, UserId.New(), true, DateTimeOffset.UtcNow).Value;
            req.MarkAvailable("1", null, epubPath, DateTimeOffset.UtcNow);
            db.Requests.Add(req);
            await db.SaveChangesAsync();
            seededId = req.Id;
        }

        using var download = await owner.GetAsync(new Uri($"/api/requests/{seededId.Value}/download", UriKind.Relative));
        await Assert.That(download.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(download.Content.Headers.ContentType?.MediaType).IsEqualTo("application/epub+zip");
        var bytes = await download.Content.ReadAsByteArrayAsync();
        await Assert.That(Encoding.UTF8.GetString(bytes)).IsEqualTo("EPUB-BINARY-BYTES");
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

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new JsonStringEnumConverter());
        return opts;
    }

    private sealed class RequestWebFactory(string tempDir, string libraryDir) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", libraryDir);
            builder.ConfigureServices(static services =>
            {
                services.ConfigureHttpClientDefaults(static b =>
                    b.ConfigurePrimaryHttpMessageHandler(static () => new FakeUpstreamHandler()));
            });
        }
    }

    private sealed class FakeUpstreamHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host.Contains("openlibrary.org", StringComparison.Ordinal))
            {
                const string work = """{"key": "/works/OL123W", "title": "Dune", "description": "Desert planet."}""";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(work, Encoding.UTF8, "application/json"),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json"),
            });
        }
    }
}
