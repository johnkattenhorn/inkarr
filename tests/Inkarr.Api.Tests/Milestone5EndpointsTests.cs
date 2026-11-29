using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Features.Follows;
using Inkarr.Features.Invites;
using Inkarr.Features.ReadingLists;
using Inkarr.Features.Settings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class Milestone5EndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-m5-api-{Guid.NewGuid():N}");
    private readonly Milestone5WebFactory _factory;

    public Milestone5EndpointsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _factory = new Milestone5WebFactory(_tempDir);
    }

    [Test]
    public async Task Notifications_and_logs_enforce_admin_rbac_and_mask_secrets_while_follows_and_csv_work()
    {
        using var owner = _factory.CreateClient();
        using var setup = await owner.PostAsJsonAsync(
            "/api/auth/setup",
            new { username = "owner", email = "owner@example.com", password = "OwnerPassword123!" });
        await Assert.That(setup.StatusCode).IsEqualTo(HttpStatusCode.OK);

        const string secretWebhook = "https://discord.com/api/webhooks/11111/super-secret-webhook-tok";
        const string secretNtfyTok = "tk_super_secret_ntfy_999";
        using var saveNotif = await owner.PutAsJsonAsync(
            "/api/settings/notifications",
            new
            {
                discordEnabled = true,
                discordWebhookAddress = secretWebhook,
                clearDiscordWebhook = false,
                ntfyEnabled = true,
                ntfyAddress = "https://ntfy.sh",
                ntfyTopic = "inkarr-test",
                ntfyToken = secretNtfyTok,
                clearNtfyToken = false,
                notifyOnRequest = true,
                notifyOnAvailable = true,
                notifyOnFailed = true,
            });
        await Assert.That(saveNotif.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var getNotif = await owner.GetAsync(new Uri("/api/settings/notifications", UriKind.Relative));
        var rawNotif = await getNotif.Content.ReadAsStringAsync();
        await Assert.That(rawNotif).DoesNotContain(secretWebhook);
        await Assert.That(rawNotif).DoesNotContain(secretNtfyTok);

        using var ownerLogs = await owner.GetAsync(new Uri("/api/settings/logs", UriKind.Relative));
        await Assert.That(ownerLogs.StatusCode).IsEqualTo(HttpStatusCode.OK);

        // Invite member and verify member cannot view notifications or logs
        using var invRes = await owner.PostAsJsonAsync("/api/invites", new { label = "Reader", expiresInDays = 7, maxUses = 1 });
        var invite = await invRes.Content.ReadFromJsonAsync<CreateInvite.Response>(JsonOptions);
        using var member = _factory.CreateClient();
        using var redeem = await member.PostAsJsonAsync(
            $"/api/invites/public/{invite!.Token}/redeem",
            new { username = "reader", email = "reader@example.com", password = "ReaderPassword123!" });
        await Assert.That(redeem.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var memberNotif = await member.GetAsync(new Uri("/api/settings/notifications", UriKind.Relative));
        await Assert.That(memberNotif.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        using var memberLogs = await member.GetAsync(new Uri("/api/settings/logs", UriKind.Relative));
        await Assert.That(memberLogs.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        // Member can manage their own follows & Goodreads CSV import
        using var followRes = await member.PostAsJsonAsync("/api/follows", new { kind = "Author", targetName = "Ursula K. Le Guin", autoRequest = true });
        await Assert.That(followRes.StatusCode).IsEqualTo(HttpStatusCode.Created);
        var createdFollow = await followRes.Content.ReadFromJsonAsync<CreateFollow.Response>(JsonOptions);
        await Assert.That(createdFollow!.Follow.TargetName).IsEqualTo("Ursula K. Le Guin");

        const string csv = "Book Id,Title,Author,ISBN13,Exclusive Shelf\n1,Earthsea,Ursula K. Le Guin,9780547773742,to-read\n";
        using var csvRes = await member.PostAsJsonAsync("/api/reading-list/goodreads", new { csvContent = csv, toReadOnly = true });
        await Assert.That(csvRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var parsedCsv = await csvRes.Content.ReadFromJsonAsync<ImportGoodreadsCsv.Response>(JsonOptions);
        await Assert.That(parsedCsv!.ImportedCount).IsEqualTo(1);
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

    private sealed class Milestone5WebFactory(string tempDir) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", Path.Combine(tempDir, "ebooks"));
            builder.ConfigureServices(static services =>
            {
                services.ConfigureHttpClientDefaults(static b =>
                    b.ConfigurePrimaryHttpMessageHandler(static () => new EmptyJsonHandler()));
            });
        }
    }

    private sealed class EmptyJsonHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"docs":[]}""", Encoding.UTF8, "application/json"),
            });
    }
}
