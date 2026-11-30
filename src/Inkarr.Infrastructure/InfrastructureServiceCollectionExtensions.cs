using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Companion;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Email;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Notifications;
using Inkarr.Infrastructure.Observability;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInkarrInfrastructure(
        this IServiceCollection services,
        string databasePath,
        string libraryDirectory)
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
        services.AddSingleton(new LibraryPathOptions(Path.GetFullPath(libraryDirectory)));
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenGenerator, RandomTokenGenerator>();
        services.AddSingleton<IRateLimiter, InMemoryRateLimiter>();
        services.AddSingleton<IOidcClient, OidcClient>();
        AddExternalClients(services);

        services.AddDbContext<InkarrDbContext>(options => options.UseSqlite(builder.ConnectionString));
        services.AddHealthChecks().AddDbContextCheck<InkarrDbContext>("database", tags: ["ready"]);

        return services;
    }

    private static void AddExternalClients(IServiceCollection services)
    {
        services.AddSingleton<HardcoverCatalogClient>();
        services.AddSingleton<OpenLibraryCatalogClient>();
        services.AddSingleton<GoogleBooksCatalogClient>();
        services.AddSingleton<ICatalogService, CompositeCatalogService>();
        services.AddSingleton<IChaptarrClient, ChaptarrClient>();
        services.AddSingleton<ISpokarrCompanionClient, SpokarrCompanionClient>();
        services.AddSingleton<ProwlarrIndexerClient>();
        services.AddSingleton<NewznabIndexerClient>();
        services.AddSingleton<IIndexerService, CompositeIndexerService>();
        services.AddSingleton<IDownloadClientAdapter, SabnzbdDownloadClient>();
        services.AddSingleton<IDownloadClientAdapter, QBittorrentDownloadClient>();
        services.AddSingleton<IDownloadClientAdapter, NzbgetDownloadClient>();
        services.AddSingleton<IDownloadClientAdapter, TransmissionDownloadClient>();
        services.AddSingleton<IDownloadClientAdapter, DelugeDownloadClient>();
        services.AddSingleton<IDownloadClientRouter, DownloadClientRouter>();
        services.AddSingleton<ILibraryAdapter, BookLoreLibraryClient>();
        services.AddSingleton<ILibraryAdapter, AudiobookshelfLibraryClient>();
        services.AddSingleton<ILibraryAdapter, KavitaLibraryClient>();
        services.AddSingleton<ILibraryAdapter, KomgaLibraryClient>();
        services.AddSingleton<ILibraryAdapter, CalibreWebLibraryClient>();
        services.AddSingleton<ILibraryService, CompositeLibraryService>();
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<IEbookEmailSender, MailKitEbookEmailSender>();
        services.AddSingleton<InMemoryLogRingBuffer>();
        AddExternalHttpClients(services);
    }

    private static void AddExternalHttpClients(IServiceCollection services)
    {
        services.AddHttpClient(OidcClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(HardcoverCatalogClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(OpenLibraryCatalogClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(GoogleBooksCatalogClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(ChaptarrClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(45));
        services.AddHttpClient(SpokarrCompanionClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(static (handler, _) =>
            {
                if (handler is SocketsHttpHandler sockets)
                {
                    sockets.UseCookies = false;
                }
                else if (handler is HttpClientHandler legacy)
                {
                    legacy.UseCookies = false;
                }
            });
        services.AddHttpClient(ProwlarrIndexerClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient(NewznabIndexerClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient(SabnzbdDownloadClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(QBittorrentDownloadClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(NzbgetDownloadClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(TransmissionDownloadClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(DelugeDownloadClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient(BookLoreLibraryClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(AudiobookshelfLibraryClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(KavitaLibraryClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(KomgaLibraryClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(CalibreWebLibraryClient.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(NotificationService.HttpClientName, static c => c.Timeout = TimeSpan.FromSeconds(15));
    }

    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InkarrDbContext>();
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await SqliteSchemaUpgrader.ApplyIncrementalSchemaAsync(db, cancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
    }
}
