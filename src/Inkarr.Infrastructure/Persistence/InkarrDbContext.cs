using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Infrastructure.Persistence;

public sealed class InkarrDbContext(DbContextOptions<InkarrDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserSession> Sessions => Set<UserSession>();
    public DbSet<InviteLink> Invites => Set<InviteLink>();
    public DbSet<OidcSettings> OidcSettings => Set<OidcSettings>();
    public DbSet<CatalogSettings> CatalogSettings => Set<CatalogSettings>();
    public DbSet<ChaptarrSettings> ChaptarrSettings => Set<ChaptarrSettings>();
    public DbSet<LibrarySettings> LibrarySettings => Set<LibrarySettings>();
    public DbSet<IndexerSettings> IndexerSettings => Set<IndexerSettings>();
    public DbSet<DownloadClientSettings> DownloadClientSettings => Set<DownloadClientSettings>();
    public DbSet<BookRequest> Requests => Set<BookRequest>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.RegisterAllInVogenEfCoreConverters();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InkarrDbContext).Assembly);
    }
}
