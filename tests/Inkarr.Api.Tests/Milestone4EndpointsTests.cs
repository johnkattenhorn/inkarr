using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Features.Invites;
using Inkarr.Features.Requests;
using Inkarr.Features.Settings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class Milestone4EndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-m4-api-{Guid.NewGuid():N}");
    private readonly Milestone4WebFactory _factory;

    public Milestone4EndpointsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _factory = new Milestone4WebFactory(_tempDir);
    }

    [Test]
    public async Task Manual_request_works_member_cannot_search_or_grab_and_secrets_stay_masked()
    {
        using var owner = _factory.CreateClient();
        using var setup = await owner.PostAsJsonAsync(
            "/api/auth/setup",
            new { username = "owner", email = "owner@example.com", password = "OwnerPassword123!" });
        await Assert.That(setup.StatusCode).IsEqualTo(HttpStatusCode.OK);

        await VerifyMaskedIndexerAndDownloadSecretsAsync(owner);

        using var invRes = await owner.PostAsJsonAsync("/api/invites", new { label = "Reader", expiresInDays = 7, maxUses = 1 });
        var invite = await invRes.Content.ReadFromJsonAsync<CreateInvite.Response>(JsonOptions);

        using var member = _factory.CreateClient();
        using var redeem = await member.PostAsJsonAsync(
            $"/api/invites/public/{invite!.Token}/redeem",
            new { username = "reader", email = "reader@example.com", password = "ReaderPassword123!" });
        await Assert.That(redeem.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var manualRes = await member.PostAsJsonAsync(
            "/api/requests/manual",
            new { title = "Rare Indie eBook", primaryAuthor = "Jane Doe", isbn13 = (string?)null, preferredFormat = "Epub" });
        await Assert.That(manualRes.StatusCode).IsEqualTo(HttpStatusCode.Created);
        var manual = await manualRes.Content.ReadFromJsonAsync<CreateManualBookRequest.Response>(JsonOptions);
        var reqId = manual!.Request.Id.Value;

        using var memberReleases = await member.GetAsync(new Uri($"/api/requests/{reqId}/releases", UriKind.Relative));
        await Assert.That(memberReleases.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        using var memberGrab = await member.PostAsJsonAsync(
            $"/api/requests/{reqId}/grab",
            new { protocol = "usenet", downloadAddress = "https://nzb.example.com/1.nzb", releaseTitle = "Rare Indie eBook" });
        await Assert.That(memberGrab.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        using var ownerReleases = await owner.GetAsync(new Uri($"/api/requests/{reqId}/releases", UriKind.Relative));
        await Assert.That(ownerReleases.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    private static async Task VerifyMaskedIndexerAndDownloadSecretsAsync(HttpClient owner)
    {
        const string prowlarrKey = "prowlarr-secret-xyz-123";
        using var saveIdx = await owner.PutAsJsonAsync(
            "/api/settings/indexers",
            new
            {
                prowlarrEnabled = true,
                prowlarrAddress = "http://prowlarr.local:9696",
                prowlarrApiKey = prowlarrKey,
                clearProwlarrApiKey = false,
                prowlarrCategories = "7020,7000",
                newznabEnabled = false,
                newznabAddress = string.Empty,
                newznabApiKey = (string?)null,
                clearNewznabApiKey = false,
                newznabCategories = "7020,7000",
                autoPickEnabled = false,
                requireAuthor = false,
                minAutoScore = 50,
            });
        await Assert.That(saveIdx.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var getIdx = await owner.GetAsync(new Uri("/api/settings/indexers", UriKind.Relative));
        var rawIdx = await getIdx.Content.ReadAsStringAsync();
        await Assert.That(rawIdx).DoesNotContain(prowlarrKey);
        var parsedIdx = await getIdx.Content.ReadFromJsonAsync<GetIndexerSettings.Response>(JsonOptions);
        await Assert.That(parsedIdx!.HasProwlarrApiKey).IsTrue();

        const string sabKey = "sabnzbd-secret-key-888";
        using var saveDl = await owner.PutAsJsonAsync(
            "/api/settings/downloads",
            new
            {
                clientKind = "sabnzbd",
                enabled = true,
                priority = 1,
                serverAddress = "http://sab.local:8080",
                username = string.Empty,
                secret = sabKey,
                clearSecret = false,
                category = "ebooks",
                pathFrom = string.Empty,
                pathTo = string.Empty,
            });
        await Assert.That(saveDl.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var getDl = await owner.GetAsync(new Uri("/api/settings/downloads", UriKind.Relative));
        var rawDl = await getDl.Content.ReadAsStringAsync();
        await Assert.That(rawDl).DoesNotContain(sabKey);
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

    private sealed class Milestone4WebFactory(string tempDir) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", Path.Combine(tempDir, "ebooks"));
            builder.ConfigureServices(static services =>
            {
                services.ConfigureHttpClientDefaults(static b =>
                    b.ConfigurePrimaryHttpMessageHandler(static () => new EmptyProwlarrHandler()));
            });
        }
    }

    private sealed class EmptyProwlarrHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json"),
            });
    }
}
