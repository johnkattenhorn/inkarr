using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Features.Invites;
using Inkarr.Features.Reader;
using Inkarr.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class ReaderEndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-reader-api-{Guid.NewGuid():N}");
    private readonly string _libraryDir;
    private readonly StubCatalogHandler _httpStub = new();
    private readonly ReaderWebFactory _factory;

    public ReaderEndpointsTests()
    {
        _libraryDir = Path.Combine(_tempDir, "ebooks");
        Directory.CreateDirectory(_libraryDir);
        _factory = new ReaderWebFactory(_tempDir, _libraryDir, _httpStub);
    }

    [Test]
    public async Task Spa_csp_allows_blob_frames_and_assets_while_keeping_script_src_strict_self()
    {
        using var client = _factory.CreateClient();
        using var res = await client.GetAsync(new Uri("/nonexistent-spa-check", UriKind.Relative));

        var csp = string.Join(" ", res.Headers.GetValues("Content-Security-Policy"));
        var directives = csp
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToDictionary(
                static d => d.Split(' ', 2)[0],
                static d => d,
                StringComparer.OrdinalIgnoreCase);

        await Assert.That(directives["script-src"]).IsEqualTo("script-src 'self'");
        await Assert.That(directives["frame-src"]).Contains("blob:");
        await Assert.That(directives["img-src"]).Contains("blob:");
        await Assert.That(directives["font-src"]).Contains("blob:");
        await Assert.That(directives["style-src"]).Contains("blob:");
        await Assert.That(directives["object-src"]).IsEqualTo("object-src 'none'");
        await Assert.That(directives["frame-ancestors"]).IsEqualTo("frame-ancestors 'none'");
    }

    [Test]
    public async Task Reading_progress_is_isolated_per_user_validated_and_deleted_with_user()
    {
        using var owner = await SetupOwnerAsync();
        using var member = await InviteMemberAsync(owner, "reader");

        using var badFraction = await owner.PutAsJsonAsync(
            "/api/reader/progress/ol%3AOL2W",
            BuildProgressPayload(fraction: 1.5));
        await Assert.That(badFraction.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        using var badCover = await owner.PutAsJsonAsync(
            "/api/reader/progress/ol%3AOL2W",
            BuildProgressPayload(coverImage: "javascript:alert(1)"));
        await Assert.That(badCover.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        using var ownerSave = await owner.PutAsJsonAsync(
            "/api/reader/progress/ol%3AOL2W",
            BuildProgressPayload(cfi: "epubcfi(/6/4!/4/2)", fraction: 0.35, chapterLabel: "Chapter 2"));
        await Assert.That(ownerSave.StatusCode).IsEqualTo(HttpStatusCode.OK);

        // Member cannot see owner's progress (IDOR check).
        using var memberGet = await member.GetAsync(new Uri("/api/reader/progress/ol%3AOL2W", UriKind.Relative));
        await Assert.That(memberGet.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        using var memberList = await member.GetAsync(new Uri("/api/reader/progress", UriKind.Relative));
        var memberItems = (await memberList.Content.ReadFromJsonAsync<ListReadingProgress.Response>(JsonOptions))!.Items;
        await Assert.That(memberItems.Count).IsEqualTo(0);

        // Member writes own progress; owner's row remains untouched.
        using var memberSave = await member.PutAsJsonAsync(
            "/api/reader/progress/ol%3AOL2W",
            BuildProgressPayload(cfi: "epubcfi(/6/8!/4/2)", fraction: 0.80, chapterLabel: "Chapter 8"));
        await Assert.That(memberSave.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var ownerGet = await owner.GetAsync(new Uri("/api/reader/progress/ol%3AOL2W", UriKind.Relative));
        var ownerProg = (await ownerGet.Content.ReadFromJsonAsync<GetReadingProgress.Response>(JsonOptions))!.Progress;
        await Assert.That(ownerProg.Cfi).IsEqualTo("epubcfi(/6/4!/4/2)");
        await Assert.That(ownerProg.Fraction).IsEqualTo(0.35);

        await DeleteMemberAndAssertProgressCleanedAsync(owner);
    }

    [Test]
    public async Task Reader_file_endpoint_supports_range_etag_and_rejects_non_epub_or_symlinks()
    {
        var epubDir = Path.Combine(_libraryDir, "Frank Herbert", "Dune");
        Directory.CreateDirectory(epubDir);
        var epubPath = Path.Combine(epubDir, "Dune.epub");
        var epubBytes = CreateMinimalEpubArchiveBytes();
        await File.WriteAllBytesAsync(epubPath, epubBytes);

        var pdfDir = Path.Combine(_libraryDir, "Isaac Asimov", "Foundation");
        Directory.CreateDirectory(pdfDir);
        await File.WriteAllBytesAsync(Path.Combine(pdfDir, "Foundation.pdf"), "%PDF-1.7\nbody"u8.ToArray());

        using var anon = _factory.CreateClient();
        using var unauth = await anon.GetAsync(new Uri("/api/reader/books/ol%3AOL2W/file", UriKind.Relative));
        await Assert.That(unauth.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        using var owner = await SetupOwnerAsync();

        // Range request returns 206 PartialContent with ETag and private Cache-Control.
        using var rangeReq = new HttpRequestMessage(HttpMethod.Get, "/api/reader/books/ol%3AOL2W/file");
        rangeReq.Headers.Range = new RangeHeaderValue(0, 3);
        using var rangeRes = await owner.SendAsync(rangeReq);
        await Assert.That(rangeRes.StatusCode).IsEqualTo(HttpStatusCode.PartialContent);
        await Assert.That(rangeRes.Content.Headers.ContentType?.MediaType).IsEqualTo("application/epub+zip");
        await Assert.That(rangeRes.Headers.ETag).IsNotNull();
        await Assert.That(rangeRes.Headers.CacheControl?.Private).IsTrue();
        var rangeBytes = await rangeRes.Content.ReadAsByteArrayAsync();
        await Assert.That(rangeBytes.SequenceEqual("PK\u0003\u0004"u8.ToArray())).IsTrue();

        // Conditional If-None-Match returns 304 NotModified.
        using var conditionalReq = new HttpRequestMessage(HttpMethod.Get, "/api/reader/books/ol%3AOL2W/file");
        conditionalReq.Headers.IfNoneMatch.Add(rangeRes.Headers.ETag!);
        using var notModified = await owner.SendAsync(conditionalReq);
        await Assert.That(notModified.StatusCode).IsEqualTo(HttpStatusCode.NotModified);

        // Non-EPUB (.pdf) rejected by embedded reader endpoint.
        using var pdfRes = await owner.GetAsync(new Uri("/api/reader/books/ol%3AOL1W/file", UriKind.Relative));
        await Assert.That(pdfRes.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await pdfRes.Content.ReadAsStringAsync()).Contains("reader.unsupported_format");

        // Spoofed .epub magic bytes rejected.
        await File.WriteAllBytesAsync(epubPath, "plain-text-not-zip"u8.ToArray());
        using var badMagic = await owner.GetAsync(new Uri("/api/reader/books/ol%3AOL2W/file", UriKind.Relative));
        await Assert.That(badMagic.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(await badMagic.Content.ReadAsStringAsync()).Contains("reader.invalid_epub");

        // Symlink outside library rejected.
        var outside = Path.Combine(_tempDir, "outside.epub");
        await File.WriteAllBytesAsync(outside, epubBytes);
        File.Delete(epubPath);
        File.CreateSymbolicLink(epubPath, outside);
        using var symlinkRes = await owner.GetAsync(new Uri("/api/reader/books/ol%3AOL2W/file", UriKind.Relative));
        await Assert.That(symlinkRes.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    private async Task DeleteMemberAndAssertProgressCleanedAsync(HttpClient owner)
    {
        Guid memberId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InkarrDbContext>();
            memberId = (await db.Users.AsNoTracking().FirstAsync(u => u.Username == "reader")).Id.Value;
        }

        using var delRes = await owner.DeleteAsync(new Uri($"/api/users/{memberId}", UriKind.Relative));
        await Assert.That(delRes.StatusCode).IsEqualTo(HttpStatusCode.OK);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InkarrDbContext>();
            var remaining = await db.ReadingProgress.AsNoTracking().CountAsync();
            await Assert.That(remaining).IsEqualTo(1);
        }
    }

    private static byte[] CreateMinimalEpubArchiveBytes()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("META-INF/container.xml");
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write("<container/>");
        }

        return ms.ToArray();
    }

    private static object BuildProgressPayload(
        string cfi = "epubcfi(/6/2!/4/2)",
        double fraction = 0.25,
        string? chapterLabel = "Chapter 1",
        string? coverImage = "https://covers.example.com/dune.jpg") => new
        {
            bookRef = "ol:OL2W",
            title = "Dune",
            primaryAuthor = "Frank Herbert",
            coverImage,
            cfi,
            fraction,
            chapterLabel,
        };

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

    private async Task<HttpClient> InviteMemberAsync(HttpClient owner, string username)
    {
        using var invRes = await owner.PostAsJsonAsync("/api/invites", new { label = "Reader", expiresInDays = 7, maxUses = 1 });
        var invite = await invRes.Content.ReadFromJsonAsync<CreateInvite.Response>(JsonOptions);
        var member = _factory.CreateClient();
        using var redeem = await member.PostAsJsonAsync(
            $"/api/invites/public/{invite!.Token}/redeem",
            new { username, email = $"{username}@example.com", password = "ReaderPassword123!" });
        await Assert.That(redeem.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return member;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new JsonStringEnumConverter());
        return opts;
    }

    private sealed class ReaderWebFactory(
        string tempDir,
        string libraryDir,
        HttpMessageHandler httpStub) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", libraryDir);
            builder.ConfigureServices(services =>
            {
                services.ConfigureHttpClientDefaults(b =>
                    b.ConfigurePrimaryHttpMessageHandler(() => httpStub));
            });
        }
    }

    private sealed class StubCatalogHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath.Contains("OL1W", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse("""{"key":"/works/OL1W","title":"Foundation","authors":[{"author":{"key":"/authors/OL1A"}}]}"""));
            }

            if (uri.AbsolutePath.Contains("OL2W", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse("""{"key":"/works/OL2W","title":"Dune","authors":[{"author":{"key":"/authors/OL2A"}}]}"""));
            }

            if (uri.AbsolutePath.Contains("OL1A", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse("""{"name":"Isaac Asimov"}"""));
            }

            if (uri.AbsolutePath.Contains("OL2A", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse("""{"name":"Frank Herbert"}"""));
            }

            return Task.FromResult(JsonResponse("""{"entries":[]}"""));
        }

        private static HttpResponseMessage JsonResponse(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
