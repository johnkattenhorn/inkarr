using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Inkarr.Features.Tests;

internal sealed class AuthFlowsTests : IAsyncDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"inkarr-auth-{Guid.NewGuid():N}.db");
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
    private InkarrDbContext? _db;

    private async Task<InkarrDbContext> CreateContextAsync()
    {
        var conn = new SqliteConnectionStringBuilder { DataSource = _dbPath }.ToString();
        var options = new DbContextOptionsBuilder<InkarrDbContext>().UseSqlite(conn).Options;
        var db = new InkarrDbContext(options);
        await db.Database.EnsureCreatedAsync();
        _db = db;
        return db;
    }

    [Test]
    public async Task Login_rate_limits_after_eight_failures_and_recovers_after_window()
    {
        var db = await CreateContextAsync();
        var hasher = new Pbkdf2PasswordHasher();
        var tokens = new RandomTokenGenerator();
        var limiter = new InMemoryRateLimiter(_clock);

        var setup = new SetupOwner.Handler(db, hasher, tokens, _clock);
        await setup.HandleAsync(new SetupOwner.Request("admin", "admin@example.com", "CorrectHorse1!"), CancellationToken.None);

        var login = new LoginWithPassword.Handler(db, hasher, tokens, limiter, _clock);
        for (var i = 0; i < 8; i++)
        {
            var attempt = await login.HandleAsync(new LoginWithPassword.Request("admin", "WrongPassword!", "10.0.0.5"), CancellationToken.None);
            await Assert.That(attempt.FirstError.Code).IsEqualTo("auth.invalid_credentials");
        }

        var blocked = await login.HandleAsync(new LoginWithPassword.Request("admin", "CorrectHorse1!", "10.0.0.5"), CancellationToken.None);
        await Assert.That(blocked.FirstError.NumericType).IsEqualTo(429);

        _clock.Advance(TimeSpan.FromMinutes(16));
        var recovered = await login.HandleAsync(new LoginWithPassword.Request("admin", "CorrectHorse1!", "10.0.0.5"), CancellationToken.None);
        await Assert.That(recovered.IsError).IsFalse();
    }

    [Test]
    public async Task Oidc_login_matches_existing_user_and_rejects_unknown_identity()
    {
        var db = await CreateContextAsync();
        var hasher = new Pbkdf2PasswordHasher();
        var tokens = new RandomTokenGenerator();
        var secrets = new PassThroughSecretProtector();

        var setup = new SetupOwner.Handler(db, hasher, tokens, _clock);
        await setup.HandleAsync(new SetupOwner.Request("john", "john@example.com", "CorrectHorse1!"), CancellationToken.None);

        var oidcSettings = OidcSettings.CreateDefault(_clock.GetUtcNow());
        oidcSettings.Update(true, "https://auth.example.com", "inkarr", "sec", "Authentik", "preferred_username", false, false, _clock.GetUtcNow());
        db.OidcSettings.Add(oidcSettings);
        await db.SaveChangesAsync();

        var strangerHandler = new CompleteOidcLogin.Handler(
            db,
            secrets,
            new FakeOidcClient(new OidcIdentity("sub-stranger", "stranger", "stranger@example.com", true)),
            tokens,
            _clock);
        var strangerResult = await strangerHandler.HandleAsync(new CompleteOidcLogin.Request("st1", "c1"), CancellationToken.None);
        await Assert.That(strangerResult.FirstError.Code).IsEqualTo("oidc.no_account");

        var knownHandler = new CompleteOidcLogin.Handler(
            db,
            secrets,
            new FakeOidcClient(new OidcIdentity("sub-john", "JOHN", "john@example.com", true)),
            tokens,
            _clock);
        var knownResult = await knownHandler.HandleAsync(new CompleteOidcLogin.Request("st2", "c2"), CancellationToken.None);
        await Assert.That(knownResult.IsError).IsFalse();
        await Assert.That(knownResult.Value.User.Username).IsEqualTo("john");
    }

    public async ValueTask DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }

    private sealed class PassThroughSecretProtector : ISecretProtector
    {
        public string Protect(string plaintext) => $"enc:{plaintext}";
        public string Unprotect(string protectedValue) => protectedValue.Replace("enc:", string.Empty, StringComparison.Ordinal);
    }

    private sealed class FakeOidcClient(OidcIdentity identity) : IOidcClient
    {
        public Task<ErrorOr<string>> TestDiscoveryAsync(string issuer, CancellationToken cancellationToken) =>
            Task.FromResult<ErrorOr<string>>(issuer);

        public Task<ErrorOr<Uri>> StartAsync(OidcConfigInput config, Uri callbackUrl, CancellationToken cancellationToken) =>
            Task.FromResult<ErrorOr<Uri>>(new Uri("https://auth.example.com/authorize"));

        public Task<ErrorOr<OidcIdentity>> CompleteAsync(OidcConfigInput config, string state, string code, CancellationToken cancellationToken) =>
            Task.FromResult<ErrorOr<OidcIdentity>>(identity);
    }
}
