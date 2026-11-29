using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Inkarr.Domain.Users;
using Inkarr.Features.Invites;
using Inkarr.Features.Settings;
using Inkarr.Features.System;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class AuthAndRbacTests : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-rbac-{Guid.NewGuid():N}");
    private readonly InkarrWebFactory _factory;

    public AuthAndRbacTests()
    {
        Directory.CreateDirectory(_tempDir);
        _factory = new InkarrWebFactory(_tempDir);
    }

    [Test]
    public async Task Owner_setup_invite_signup_and_rbac_are_enforced()
    {
        using var anonClient = _factory.CreateClient();
        using var unauthUsers = await anonClient.GetAsync(new Uri("/api/users", UriKind.Relative));
        await Assert.That(unauthUsers.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);

        using var ownerClient = await CreateSignedInOwnerAsync("owner");
        using var memberClient = await CreateInvitedMemberAsync(ownerClient, "reader");

        using var memberUsers = await memberClient.GetAsync(new Uri("/api/users", UriKind.Relative));
        using var memberOidc = await memberClient.GetAsync(new Uri("/api/settings/oidc", UriKind.Relative));
        await Assert.That(memberUsers.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(memberOidc.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);

        var memberStatus = await memberClient.GetFromJsonAsync<GetSystemStatus.Response>("/api/status", JsonOptions);
        var memberId = memberStatus!.User!.Id; // signed-in member asserted above
        using var disableRes = await ownerClient.PutAsJsonAsync(
            $"/api/users/{memberId.Value}",
            new
            {
                role = nameof(UserRole.User),
                canRequest = true,
                autoApprove = false,
                manageRequests = false,
                isDisabled = true,
            });
        await Assert.That(disableRes.StatusCode).IsEqualTo(HttpStatusCode.OK);

        var afterDisable = await memberClient.GetFromJsonAsync<GetSystemStatus.Response>("/api/status", JsonOptions);
        await Assert.That(afterDisable!.User).IsNull(); // disabling revoked active sessions
    }

    [Test]
    public async Task Oidc_client_secret_is_encrypted_and_never_returned()
    {
        using var ownerClient = await CreateSignedInOwnerAsync("owner2");
        const string secretValue = "super-secret-oidc-value-999";

        using var saveOidc = await ownerClient.PutAsJsonAsync(
            "/api/settings/oidc",
            new
            {
                enabled = true,
                issuer = "https://auth.example.com",
                clientId = "inkarr",
                clientSecret = secretValue,
                clearClientSecret = false,
                buttonLabel = "Authentik",
                usernameClaim = "preferred_username",
                hidePasswordForm = false,
                autoLaunch = false,
            });
        await Assert.That(saveOidc.StatusCode).IsEqualTo(HttpStatusCode.OK);

        using var readOidc = await ownerClient.GetAsync(new Uri("/api/settings/oidc", UriKind.Relative));
        var rawJson = await readOidc.Content.ReadAsStringAsync();
        await Assert.That(rawJson).DoesNotContain(secretValue);

        var parsedOidc = await readOidc.Content.ReadFromJsonAsync<GetOidcSettings.Response>();
        await Assert.That(parsedOidc!.HasClientSecret).IsTrue(); // response returned 200 JSON
    }

    private async Task<HttpClient> CreateSignedInOwnerAsync(string username)
    {
        var client = _factory.CreateClient();
        var status = await client.GetFromJsonAsync<GetSystemStatus.Response>("/api/status", JsonOptions);
        if (status?.SetupRequired == true)
        {
            using var setupRes = await client.PostAsJsonAsync(
                "/api/auth/setup",
                new { username, email = $"{username}@example.com", password = "OwnerPassword123!" });
            await Assert.That(setupRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
            var setCookie = string.Join(';', setupRes.Headers.GetValues("Set-Cookie"));
            await Assert.That(setCookie).Contains("httponly", StringComparison.OrdinalIgnoreCase);
            return client;
        }

        using var loginRes = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { username = "owner", password = "OwnerPassword123!" });
        await Assert.That(loginRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return client;
    }

    private async Task<HttpClient> CreateInvitedMemberAsync(HttpClient ownerClient, string username)
    {
        using var inviteRes = await ownerClient.PostAsJsonAsync(
            "/api/invites",
            new { label = "Family", expiresInDays = 7, maxUses = 1 });
        await Assert.That(inviteRes.StatusCode).IsEqualTo(HttpStatusCode.Created);
        var createdInvite = await inviteRes.Content.ReadFromJsonAsync<CreateInvite.Response>();

        var memberClient = _factory.CreateClient();
        using var redeemRes = await memberClient.PostAsJsonAsync(
            $"/api/invites/public/{createdInvite!.Token}/redeem", // asserted 201 above
            new { username, email = $"{username}@example.com", password = "ReaderPassword123!" });
        await Assert.That(redeemRes.StatusCode).IsEqualTo(HttpStatusCode.OK);
        return memberClient;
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

    private sealed class InkarrWebFactory(string tempDir) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Inkarr:DataDir", tempDir);
            builder.UseSetting("Inkarr:LibraryDir", Path.Combine(tempDir, "ebooks"));
            builder.ConfigureServices(static services =>
            {
                services.ConfigureHttpClientDefaults(static b =>
                    b.ConfigurePrimaryHttpMessageHandler(static () => new RefuseUnfakedHandler()));
            });
        }
    }

    private sealed class RefuseUnfakedHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException($"Unfaked outbound HTTP request to {request.RequestUri}");
    }
}
