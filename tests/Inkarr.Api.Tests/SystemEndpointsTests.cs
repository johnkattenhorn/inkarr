using System.Net;
using System.Net.Http.Json;
using Inkarr.Features.System;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Api.Tests;

internal sealed class SystemEndpointsTests : IAsyncDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"inkarr-api-{Guid.NewGuid():N}");
    private readonly InkarrWebFactory _factory;

    public SystemEndpointsTests()
    {
        Directory.CreateDirectory(_tempDir);
        _factory = new InkarrWebFactory(_tempDir);
    }

    [Test]
    public async Task Alive_and_health_endpoints_return_ok_json()
    {
        using var client = _factory.CreateClient();

        using var alive = await client.GetAsync(new Uri("/alive", UriKind.Relative));
        using var health = await client.GetAsync(new Uri("/health", UriKind.Relative));

        await Assert.That(alive.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(health.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(alive.Content.Headers.ContentType?.MediaType).IsEqualTo("application/json");
    }

    [Test]
    public async Task Status_endpoint_returns_initial_setup_state_and_security_headers()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/status", UriKind.Relative));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Headers.Contains("X-Content-Type-Options")).IsTrue();
        await Assert.That(response.Headers.Contains("Server")).IsFalse();

        var body = await response.Content.ReadFromJsonAsync<GetSystemStatus.Response>();
        await Assert.That(body).IsNotNull();
        await Assert.That(body!.SetupRequired).IsTrue(); // asserted non-null immediately above
        await Assert.That(body.RequestCount).IsEqualTo(0);

        var apiCsp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        await Assert.That(apiCsp).Contains("default-src 'none'");
    }

    [Test]
    public async Task Non_api_routes_use_spa_csp_without_coep_blocking_external_covers()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        await Assert.That(csp).Contains("script-src 'self'");
        await Assert.That(csp).Contains("img-src 'self' data: blob: https:");
        await Assert.That(csp).DoesNotContain("default-src 'none'");
        await Assert.That(response.Headers.Contains("Cross-Origin-Embedder-Policy")).IsFalse();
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
