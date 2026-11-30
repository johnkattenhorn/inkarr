using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Delivery;
using Inkarr.Features.Invites;
using Inkarr.Features.Profile;
using Inkarr.Features.Requests;
using Inkarr.Features.Settings;
using Inkarr.Infrastructure.Email;
using Inkarr.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Inkarr.Api.Tests;

internal sealed class SmtpAndKindleEndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-smtp-api-{Guid.NewGuid():N}");
    private readonly string _libraryDir;
    private readonly FakeEbookEmailSender _emailSender = new();
    private readonly StubOpenLibraryHandler _httpStub = new();
    private readonly SmtpWebFactory _factory;

    public SmtpAndKindleEndpointsTests()
    {
        _libraryDir = Path.Combine(_tempDir, "ebooks");
        Directory.CreateDirectory(_libraryDir);
        _factory = new SmtpWebFactory(_tempDir, _libraryDir, _emailSender, _httpStub);
    }

    [Test]
    public async Task Admin_configures_smtp_with_masked_password_enforces_rbac_and_sends_epub_to_kindle()
    {
        var epubDir = Path.Combine(_libraryDir, "Frank Herbert", "Dune");
        Directory.CreateDirectory(epubDir);
        await File.WriteAllBytesAsync(Path.Combine(epubDir, "Dune.epub"), "PK\u0003\u0004kindle-epub"u8.ToArray());

        using var owner = await SetupOwnerAsync();
        using var member = await InviteMemberAsync(owner);

        using var memberSmtp = await member.GetAsync(new Uri("/api/settings/smtp", UriKind.Relative));
        await Assert.That(memberSmtp.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        await SaveSmtpAsync(owner, maxAttachmentMb: 45);

        using var getSmtp = await owner.GetAsync(new Uri("/api/settings/smtp", UriKind.Relative));
        var raw = await getSmtp.Content.ReadAsStringAsync();
        await Assert.That(raw).DoesNotContain("SuperSecretSmtpPass!42");
        var parsed = JsonSerializer.Deserialize<GetSmtpSettings.Response>(raw, JsonOptions);
        await Assert.That(parsed!.HasPassword).IsTrue();

        using var testRes = await owner.PostAsJsonAsync(
            "/api/settings/smtp/test",
            new
            {
                host = "smtp.example.com",
                port = 587,
                securityMode = "StartTls",
                username = "mailer",
                password = (string?)null,
                fromAddress = "inkarr@example.com",
                fromName = "Inkarr",
                maxAttachmentMb = 45,
                recipientAddress = "test@example.com",
            });
        await Assert.That(testRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(_emailSender.TestRecipients).Contains("test@example.com");

        using var saveProfile = await member.PutAsJsonAsync(
            "/api/profile",
            new { preferredFormat = EbookFormat.Epub, kindleEmail = "reader@kindle.com", autoSendToKindle = true, updateKindleSettings = true });
        await Assert.That(saveProfile.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var profile = (await saveProfile.Content.ReadFromJsonAsync<UpdateMyReaderProfile.Response>(JsonOptions))!.Profile;
        await Assert.That(profile.SmtpEnabled).IsTrue();
        await Assert.That(profile.SmtpFromAddress).IsEqualTo("inkarr@example.com");

        using var sendRes = await member.PostAsync(new Uri("/api/catalog/books/ol%3AOL2W/send-to-kindle", UriKind.Relative), content: null);
        await Assert.That(sendRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var sent = await sendRes.Content.ReadFromJsonAsync<SendBookToKindle.Response>(JsonOptions);
        await Assert.That(sent!.RecipientAddress).IsEqualTo("reader@kindle.com");
        await Assert.That(_emailSender.SentBooks.Count).IsEqualTo(1);
        await Assert.That(_emailSender.SentBooks[0].FileName).Contains("Dune");
    }

    [Test]
    public async Task Rejects_oversize_and_unsupported_formats_and_rate_limits_kindle_delivery()
    {
        using var owner = await SetupOwnerAsync();
        await SaveSmtpAsync(owner, maxAttachmentMb: 1);

        using var saveProfile = await owner.PutAsJsonAsync(
            "/api/profile",
            new { preferredFormat = EbookFormat.Epub, kindleEmail = "owner@kindle.com", autoSendToKindle = false, updateKindleSettings = true });
        await Assert.That(saveProfile.StatusCode).IsEqualTo(HttpStatusCode.OK);

        // Seed both an unsupported .azw3 and an oversize EPUB (> 1 MB cap) before scanning.
        var azwDir = Path.Combine(_libraryDir, "Isaac Asimov", "Foundation");
        Directory.CreateDirectory(azwDir);
        await File.WriteAllBytesAsync(Path.Combine(azwDir, "Foundation.azw3"), "azw3-bytes"u8.ToArray());

        var bigDir = Path.Combine(_libraryDir, "Frank Herbert", "Dune");
        Directory.CreateDirectory(bigDir);
        var epubPath = Path.Combine(bigDir, "Dune.epub");
        await File.WriteAllBytesAsync(epubPath, new byte[1_200_000]);

        using var badFmt = await owner.PostAsync(new Uri("/api/catalog/books/ol%3AOL1W/send-to-kindle", UriKind.Relative), content: null);
        await Assert.That(badFmt.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await badFmt.Content.ReadAsStringAsync()).Contains("kindle.unsupported_format");

        using var tooBig = await owner.PostAsync(new Uri("/api/catalog/books/ol%3AOL2W/send-to-kindle", UriKind.Relative), content: null);
        await Assert.That(tooBig.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await tooBig.Content.ReadAsStringAsync()).Contains("kindle.file_too_large");

        // Shrink file under cap and verify rate limit triggers 429 on 11th send.
        await File.WriteAllBytesAsync(epubPath, "PK\u0003\u0004small-epub"u8.ToArray());
        var lastStatus = HttpStatusCode.OK;
        for (var i = 0; i < 11; i++)
        {
            using var attempt = await owner.PostAsync(new Uri("/api/catalog/books/ol%3AOL2W/send-to-kindle", UriKind.Relative), content: null);
            lastStatus = attempt.StatusCode;
        }

        await Assert.That(lastStatus).IsEqualTo(HttpStatusCode.TooManyRequests);
    }

    [Test]
    public async Task Auto_send_failure_does_not_prevent_request_from_becoming_available()
    {
        var epubDir = Path.Combine(_libraryDir, "Frank Herbert", "Dune");
        Directory.CreateDirectory(epubDir);
        var epubPath = Path.Combine(epubDir, "Dune.epub");
        await File.WriteAllBytesAsync(epubPath, "PK\u0003\u0004auto-send-epub"u8.ToArray());

        using var owner = await SetupOwnerAsync();
        await SaveSmtpAsync(owner, maxAttachmentMb: 45);
        using var saveProfile = await owner.PutAsJsonAsync(
            "/api/profile",
            new { preferredFormat = EbookFormat.Epub, kindleEmail = "owner@kindle.com", autoSendToKindle = true, updateKindleSettings = true });
        await Assert.That(saveProfile.StatusCode).IsEqualTo(HttpStatusCode.OK);

        // Configure Chaptarr and create a Downloading request that transitions to Available during poll.
        await SaveChaptarrAsync(owner);
        var reqId = await SeedDownloadingRequestAsync();

        _httpStub.ChaptarrDonePath = epubPath;
        _emailSender.FailNextSend = true;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var poll = scope.ServiceProvider.GetRequiredService<IHandler<PollActiveRequests.Request, PollActiveRequests.Response>>();
            var res = await poll.HandleAsync(new PollActiveRequests.Request(), CancellationToken.None);
            await Assert.That(res.IsError).IsFalse();
            await Assert.That(res.Value.CompletedCount).IsEqualTo(1);

            var db = scope.ServiceProvider.GetRequiredService<InkarrDbContext>();
            var updated = await db.Requests.AsNoTracking().FirstAsync(r => r.Id == reqId);
            await Assert.That(updated.Status).IsEqualTo(RequestStatus.Available);
            await Assert.That(_emailSender.AttemptedSends).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Stored_smtp_password_is_not_reused_when_host_or_security_changes()
    {
        using var owner = await SetupOwnerAsync();
        await SaveSmtpAsync(owner, maxAttachmentMb: 45);

        using var hostChangeTest = await owner.PostAsJsonAsync(
            "/api/settings/smtp/test",
            BuildSmtpTestPayload(host: "attacker.example.com"));
        await Assert.That(hostChangeTest.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await hostChangeTest.Content.ReadAsStringAsync()).Contains("smtp.password_required");

        using var tlsDowngradeTest = await owner.PostAsJsonAsync(
            "/api/settings/smtp/test",
            BuildSmtpTestPayload(securityMode: "None"));
        await Assert.That(tlsDowngradeTest.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(_emailSender.TestRecipients.Count).IsEqualTo(0);

        using var zeroSizeTest = await owner.PostAsJsonAsync(
            "/api/settings/smtp/test",
            BuildSmtpTestPayload(maxAttachmentMb: 0));
        await Assert.That(zeroSizeTest.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        using var hostChangeSave = await owner.PutAsJsonAsync(
            "/api/settings/smtp",
            new
            {
                enabled = true,
                host = "attacker.example.com",
                port = 587,
                securityMode = "StartTls",
                username = "mailer",
                password = (string?)null,
                clearPassword = false,
                fromAddress = "inkarr@example.com",
                fromName = "Inkarr",
                maxAttachmentMb = 45,
            });
        await Assert.That(hostChangeSave.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await hostChangeSave.Content.ReadAsStringAsync()).Contains("smtp.password_required");
    }

    private static object BuildSmtpTestPayload(
        string host = "smtp.example.com",
        string securityMode = "StartTls",
        int maxAttachmentMb = 45) => new
        {
            host,
            port = 587,
            securityMode,
            username = "mailer",
            password = (string?)null,
            fromAddress = "inkarr@example.com",
            fromName = "Inkarr",
            maxAttachmentMb,
            recipientAddress = "test@example.com",
        };

    [Test]
    public async Task MailKit_sender_blocks_imds_link_local_and_cleartext_auth_to_non_loopback()
    {
        var sender = new MailKitEbookEmailSender();
        var now = DateTimeOffset.UtcNow;

        var imds = Inkarr.Domain.Settings.SmtpSettings.CreateDefault(now);
        imds.Update(true, "169.254.169.254", 25, "None", string.Empty, null, "inkarr@example.com", "Inkarr", 45, now);
        var imdsRes = await sender.TestConnectionAsync(new SmtpRuntimeConfig(string.Empty, imds), "reader@kindle.com", CancellationToken.None);
        await Assert.That(imdsRes.IsError).IsTrue();
        await Assert.That(imdsRes.FirstError.Code).IsEqualTo("smtp.forbidden_host");

        var cleartext = Inkarr.Domain.Settings.SmtpSettings.CreateDefault(now);
        cleartext.Update(true, "192.0.2.10", 587, "None", "mailer", null, "inkarr@example.com", "Inkarr", 45, now);
        var clearRes = await sender.TestConnectionAsync(new SmtpRuntimeConfig("secret", cleartext), "reader@kindle.com", CancellationToken.None);
        await Assert.That(clearRes.IsError).IsTrue();
        await Assert.That(clearRes.FirstError.Code).IsEqualTo("smtp.cleartext_auth_forbidden");
    }

    [Test]
    public async Task Blocks_invalid_magic_bytes_symlinks_and_users_without_request_permission()
    {
        var epubDir = Path.Combine(_libraryDir, "Frank Herbert", "Dune");
        Directory.CreateDirectory(epubDir);
        var epubPath = Path.Combine(epubDir, "Dune.epub");
        await File.WriteAllBytesAsync(epubPath, "not-a-zip-file"u8.ToArray());

        using var owner = await SetupOwnerAsync();
        await SaveSmtpAsync(owner, maxAttachmentMb: 45);
        using var saveOwnerProfile = await owner.PutAsJsonAsync(
            "/api/profile",
            new { preferredFormat = EbookFormat.Epub, kindleEmail = "owner@kindle.com", autoSendToKindle = false, updateKindleSettings = true });
        await Assert.That(saveOwnerProfile.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var badMagic = await owner.PostAsync(new Uri("/api/catalog/books/ol%3AOL2W/send-to-kindle", UriKind.Relative), content: null);
        await Assert.That(badMagic.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await badMagic.Content.ReadAsStringAsync()).Contains("kindle.invalid_file_content");

        // Replace with a symlink pointing outside LibraryDir; resolver must reject it.
        var outsideFile = Path.Combine(_tempDir, "secret.epub");
        await File.WriteAllBytesAsync(outsideFile, "PK\u0003\u0004outside-secret"u8.ToArray());
        File.Delete(epubPath);
        File.CreateSymbolicLink(epubPath, outsideFile);

        using var symlinkSend = await owner.PostAsync(new Uri("/api/catalog/books/ol%3AOL2W/send-to-kindle", UriKind.Relative), content: null);
        await Assert.That(symlinkSend.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // Read-only user (CanRequest = false) is forbidden from relaying Kindle mail.
        using var member = await InviteMemberAsync(owner);
        await RevokeMemberCanRequestAsync();
        using var roSend = await member.PostAsync(new Uri("/api/catalog/books/ol%3AOL2W/send-to-kindle", UriKind.Relative), content: null);
        await Assert.That(roSend.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    private async Task RevokeMemberCanRequestAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InkarrDbContext>();
        var user = await db.Users.AsTracking().FirstAsync(u => u.Username == "reader");
        user.UpdateAccess(UserRole.User, canRequest: false, autoApprove: false, manageRequests: false, isDisabled: false);
        await db.SaveChangesAsync();
    }

    private async Task SaveChaptarrAsync(HttpClient owner)
    {
        using var saveChaptarr = await owner.PutAsJsonAsync(
            "/api/settings/chaptarr",
            new
            {
                enabled = true,
                serverAddress = "http://chaptarr.test:8789",
                apiKey = "chaptarr-key",
                clearApiKey = false,
                rootFolderPath = "/books",
                qualityProfileId = 1,
                metadataProfileId = 1,
                pathFrom = "/books",
                pathTo = _libraryDir,
            });
        await Assert.That(saveChaptarr.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    private async Task<RequestId> SeedDownloadingRequestAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InkarrDbContext>();
        var user = await db.Users.FirstAsync();
        var req = BookRequest.Create(
            BookRef.From("ol:OL2W"),
            "Dune",
            "Frank Herbert",
            EbookFormat.Epub,
            user.Id,
            autoApprove: true,
            DateTimeOffset.UtcNow,
            isbn13: "9780441172719").Value;
        req.MarkHandedToClient("chaptarr", "55", DateTimeOffset.UtcNow);
        db.Requests.Add(req);
        await db.SaveChangesAsync();
        return req.Id;
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        _httpStub.Dispose();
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

    private static async Task SaveSmtpAsync(HttpClient owner, int maxAttachmentMb)
    {
        using var saveSmtp = await owner.PutAsJsonAsync(
            "/api/settings/smtp",
            new
            {
                enabled = true,
                host = "smtp.example.com",
                port = 587,
                securityMode = "StartTls",
                username = "mailer",
                password = "SuperSecretSmtpPass!42",
                clearPassword = false,
                fromAddress = "inkarr@example.com",
                fromName = "Inkarr",
                maxAttachmentMb,
            });
        await Assert.That(saveSmtp.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new JsonStringEnumConverter());
        return opts;
    }

    private sealed class SmtpWebFactory(
        string tempDir,
        string libraryDir,
        FakeEbookEmailSender emailSender,
        HttpMessageHandler httpStub) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", libraryDir);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEbookEmailSender>();
                services.AddSingleton<IEbookEmailSender>(emailSender);
                services.ConfigureHttpClientDefaults(b =>
                    b.ConfigurePrimaryHttpMessageHandler(() => httpStub));
            });
        }
    }

    private sealed class FakeEbookEmailSender : IEbookEmailSender
    {
        public List<string> TestRecipients { get; } = [];
        public List<EbookEmailRequest> SentBooks { get; } = [];
        public int AttemptedSends { get; private set; }
        public bool FailNextSend { get; set; }

        public Task<ErrorOr<Success>> TestConnectionAsync(
            SmtpRuntimeConfig config,
            string recipientAddress,
            CancellationToken cancellationToken)
        {
            TestRecipients.Add(recipientAddress);
            return Task.FromResult<ErrorOr<Success>>(Result.Success);
        }

        public Task<ErrorOr<Success>> SendEbookAsync(
            SmtpRuntimeConfig config,
            EbookEmailRequest request,
            CancellationToken cancellationToken)
        {
            AttemptedSends++;
            if (FailNextSend)
            {
                FailNextSend = false;
                return Task.FromResult<ErrorOr<Success>>(Error.Failure("smtp.send_failed", "Simulated SMTP outage."));
            }

            SentBooks.Add(request);
            return Task.FromResult<ErrorOr<Success>>(Result.Success);
        }
    }

    private sealed class StubOpenLibraryHandler : HttpMessageHandler
    {
        public string ChaptarrDonePath { get; set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.Host.Contains("openlibrary.org", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleOpenLibrary(uri));
            }

            if (string.Equals(uri.Host, "chaptarr.test", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(HandleChaptarr(uri));
            }

            return Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}"));
        }

        private static HttpResponseMessage HandleOpenLibrary(Uri uri)
        {
            if (uri.AbsolutePath.Contains("OL1W", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """{"key":"/works/OL1W","title":"Foundation","authors":[{"author":{"key":"/authors/OL1A"}}]}""");
            }

            if (uri.AbsolutePath.Contains("OL2W", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """{"key":"/works/OL2W","title":"Dune","authors":[{"author":{"key":"/authors/OL2A"}}]}""");
            }

            if (uri.AbsolutePath.Contains("OL1A", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """{"name":"Isaac Asimov"}""");
            }

            if (uri.AbsolutePath.Contains("OL2A", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, """{"name":"Frank Herbert"}""");
            }

            return JsonResponse(HttpStatusCode.OK, """{"entries":[]}""");
        }

        private HttpResponseMessage HandleChaptarr(Uri uri)
        {
            if (uri.AbsolutePath.Contains("/api/v1/bookfile", StringComparison.OrdinalIgnoreCase))
            {
                var body = JsonSerializer.Serialize(new[]
                {
                    new { id = 1, path = ChaptarrDonePath, mediaType = 1 },
                });
                return JsonResponse(HttpStatusCode.OK, body);
            }

            return JsonResponse(HttpStatusCode.OK, """{"records":[]}""");
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
