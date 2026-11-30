using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using Inkarr.Domain.Books;
using Inkarr.Features.Invites;
using Inkarr.Features.Profile;
using Inkarr.Features.Users;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace Inkarr.Api.Tests;

internal sealed class OpdsAndProfileEndpointsTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-opds-api-{Guid.NewGuid():N}");
    private readonly string _libraryDir;
    private readonly OpdsWebFactory _factory;

    public OpdsAndProfileEndpointsTests()
    {
        _libraryDir = Path.Combine(_tempDir, "ebooks");
        Directory.CreateDirectory(_libraryDir);
        _factory = new OpdsWebFactory(_tempDir, _libraryDir);
    }

    [Test]
    public async Task Profile_rotates_show_once_opds_token_streams_valid_feeds_and_revokes_immediately()
    {
        // Include hostile XML characters in title/author folder names to verify strict XML escaping.
        var bookDir = Path.Combine(_libraryDir, "Frank & <Herbert>", "Dune \"Special\"");
        Directory.CreateDirectory(bookDir);
        var epubBytes = "PK\x03\x04opds-epub-payload"u8.ToArray();
        await File.WriteAllBytesAsync(Path.Combine(bookDir, "Dune.epub"), epubBytes);

        using var owner = await SetupOwnerAsync();

        using var updatePref = await owner.PutAsJsonAsync("/api/profile", new { preferredFormat = EbookFormat.Kepub });
        await Assert.That(updatePref.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var rotateRes = await owner.PostAsync(new Uri("/api/profile/opds/rotate", UriKind.Relative), content: null);
        await Assert.That(rotateRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var rotated = await rotateRes.Content.ReadFromJsonAsync<RotateOpdsToken.Response>(JsonOptions);
        await Assert.That(rotated!.Token.Length).IsGreaterThanOrEqualTo(32);
        await Assert.That(rotated.Profile.HasOpdsToken).IsTrue();

        // Subsequent GET must NEVER return the plaintext OPDS token.
        using var getProfile = await owner.GetAsync(new Uri("/api/profile", UriKind.Relative));
        var rawProfile = await getProfile.Content.ReadAsStringAsync();
        await Assert.That(rawProfile).DoesNotContain(rotated.Token);

        // Missing credentials -> 401 with WWW-Authenticate Basic challenge.
        using var client = _factory.CreateClient();
        using var noAuth = await client.GetAsync(new Uri("/opds", UriKind.Relative));
        await Assert.That(noAuth.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        await Assert.That(noAuth.Headers.WwwAuthenticate.ToString()).Contains("Basic");

        // Account login password must NOT work as an OPDS token.
        SetBasicAuth(client, "owner", "OwnerPassword123!");
        using var wrongPass = await client.GetAsync(new Uri("/opds", UriKind.Relative));
        await Assert.That(wrongPass.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        // Valid username + OPDS token -> 200 valid Atom XML + Cache-Control private, no-store.
        SetBasicAuth(client, "owner", rotated.Token);
        using var rootRes = await client.GetAsync(new Uri("/opds", UriKind.Relative));
        await Assert.That(rootRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(rootRes.Headers.CacheControl?.NoStore).IsTrue();
        var rootXml = ParseSafeXml(await rootRes.Content.ReadAsStringAsync());
        await Assert.That(rootXml.Root!.Name).IsEqualTo(Atom + "feed");

        using var allRes = await client.GetAsync(new Uri("/opds/all", UriKind.Relative));
        await Assert.That(allRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var allXml = ParseSafeXml(await allRes.Content.ReadAsStringAsync());
        var entry = allXml.Root!.Elements(Atom + "entry").Single();
        await Assert.That(entry.Element(Atom + "title")!.Value).IsEqualTo("Dune \"Special\"");
        await Assert.That(entry.Element(Atom + "author")!.Element(Atom + "name")!.Value).IsEqualTo("Frank & <Herbert>");

        var acqHref = entry.Elements(Atom + "link")
            .Single(static l => string.Equals((string?)l.Attribute("rel"), "http://opds-spec.org/acquisition", StringComparison.Ordinal))
            .Attribute("href")!.Value;
        await Assert.That(acqHref.StartsWith("/opds/books/", StringComparison.Ordinal)).IsTrue();

        await VerifyDownloadSearchAndRevokeAsync(owner, client, acqHref, epubBytes);
    }

    private static async Task VerifyDownloadSearchAndRevokeAsync(
        HttpClient owner,
        HttpClient client,
        string acqHref,
        byte[] epubBytes)
    {
        using var dlRes = await client.GetAsync(new Uri(acqHref, UriKind.Relative));
        await Assert.That(dlRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(dlRes.Content.Headers.ContentType?.MediaType).IsEqualTo("application/epub+zip");
        await Assert.That(await dlRes.Content.ReadAsByteArrayAsync()).IsEquivalentTo(epubBytes);
        // Search and OpenSearch description work with same token.
        using var searchRes = await client.GetAsync(new Uri("/opds/search?q=Dune", UriKind.Relative));
        await Assert.That(searchRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var searchXml = ParseSafeXml(await searchRes.Content.ReadAsStringAsync());
        await Assert.That(searchXml.Root!.Elements(Atom + "entry").Count()).IsEqualTo(1);

        using var osRes = await client.GetAsync(new Uri("/opds/opensearch.xml", UriKind.Relative));
        await Assert.That(osRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        ParseSafeXml(await osRes.Content.ReadAsStringAsync());

        // Unknown OPDS route returns 404 problem, never SPA HTML.
        using var unknownRes = await client.GetAsync(new Uri("/opds/does-not-exist", UriKind.Relative));
        await Assert.That(unknownRes.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

        // Revoking the OPDS token immediately invalidates Basic Auth.
        using var revokeRes = await owner.DeleteAsync(new Uri("/api/profile/opds", UriKind.Relative));
        await Assert.That(revokeRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        using var afterRevoke = await client.GetAsync(new Uri("/opds", UriKind.Relative));
        await Assert.That(afterRevoke.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Opds_blocks_path_traversal_disabled_users_and_rate_limits_brute_force()
    {
        await File.WriteAllBytesAsync(Path.Combine(_tempDir, "secret.epub"), "outside-secret"u8.ToArray());

        using var owner = await SetupOwnerAsync();
        using var member = await InviteMemberAsync(owner);

        using var memberRot = await member.PostAsync(new Uri("/api/profile/opds/rotate", UriKind.Relative), content: null);
        var memberToken = (await memberRot.Content.ReadFromJsonAsync<RotateOpdsToken.Response>(JsonOptions))!.Token;

        using var opdsClient = _factory.CreateClient();
        SetBasicAuth(opdsClient, "reader", memberToken);

        // Path traversal encoded as URL-safe Base64 for "../secret.epub" must be rejected.
        var evilKey = Convert.ToBase64String("../secret.epub"u8.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        using var traversalRes = await opdsClient.GetAsync(new Uri($"/opds/books/{evilKey}/download", UriKind.Relative));
        await Assert.That(traversalRes.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        // Disabling the member immediately cuts off OPDS access.
        using var usersRes = await owner.GetAsync(new Uri("/api/users", UriKind.Relative));
        var usersList = await usersRes.Content.ReadFromJsonAsync<ListUsers.Response>(JsonOptions);
        var readerId = usersList!.Users
            .Single(static u => string.Equals(u.User.Username, "reader", StringComparison.Ordinal))
            .User.Id.Value;

        using var disableRes = await owner.PutAsJsonAsync(
            $"/api/users/{readerId}",
            new { role = "User", canRequest = true, autoApprove = false, manageRequests = false, isDisabled = true });
        await Assert.That(disableRes.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var disabledOpds = await opdsClient.GetAsync(new Uri("/opds", UriKind.Relative));
        await Assert.That(disabledOpds.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        // Brute-force attempts trigger 429 Too Many Requests.
        SetBasicAuth(opdsClient, "owner", "wrong-token");
        var lastStatus = HttpStatusCode.Unauthorized;
        for (var i = 0; i < 12; i++)
        {
            using var attempt = await opdsClient.GetAsync(new Uri("/opds", UriKind.Relative));
            lastStatus = attempt.StatusCode;
            if (lastStatus == HttpStatusCode.TooManyRequests)
            {
                break;
            }
        }

        await Assert.That(lastStatus).IsEqualTo(HttpStatusCode.TooManyRequests);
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

    private static void SetBasicAuth(HttpClient client, string username, string password)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", encoded);
    }

    private static XDocument ParseSafeXml(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var sr = new StringReader(xml);
        using var reader = XmlReader.Create(sr, settings);
        return XDocument.Load(reader);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opts.Converters.Add(new JsonStringEnumConverter());
        return opts;
    }

    private sealed class OpdsWebFactory(string tempDir, string libraryDir) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", libraryDir);
        }
    }
}
