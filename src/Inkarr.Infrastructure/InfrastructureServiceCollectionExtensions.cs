using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInkarrInfrastructure(this IServiceCollection services, string databasePath)
    {
        var fullPath = Path.GetFullPath(databasePath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        };

        services.AddMemoryCache();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenGenerator, RandomTokenGenerator>();
        services.AddSingleton<IRateLimiter, InMemoryRateLimiter>();
        services.AddSingleton<IOidcClient, OidcClient>();
        services.AddSingleton<HardcoverCatalogClient>();
        services.AddSingleton<OpenLibraryCatalogClient>();
        services.AddSingleton<GoogleBooksCatalogClient>();
        services.AddSingleton<ICatalogService, CompositeCatalogService>();

        services.AddHttpClient(OidcClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(HardcoverCatalogClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(OpenLibraryCatalogClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(GoogleBooksCatalogClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));

        services.AddDbContext<InkarrDbContext>(options => options.UseSqlite(builder.ConnectionString));
        services.AddHealthChecks().AddDbContextCheck<InkarrDbContext>("database", tags: ["ready"]);

        return services;
    }

    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InkarrDbContext>();
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
    }
}
