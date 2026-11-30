using Inkarr.Domain.Follows;
using Inkarr.Domain.Reader;
using Inkarr.Domain.ReadingLists;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Infrastructure.Persistence;

public sealed class InkarrDbContext(DbContextOptions<InkarrDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserReaderProfile> ReaderProfiles => Set<UserReaderProfile>();
    public DbSet<ReadingProgress> ReadingProgress => Set<ReadingProgress>();
    public DbSet<UserSession> Sessions => Set<UserSession>();
    public DbSet<InviteLink> Invites => Set<InviteLink>();
    public DbSet<OidcSettings> OidcSettings => Set<OidcSettings>();
    public DbSet<CatalogSettings> CatalogSettings => Set<CatalogSettings>();
    public DbSet<ChaptarrSettings> ChaptarrSettings => Set<ChaptarrSettings>();
    public DbSet<SpokarrSettings> SpokarrSettings => Set<SpokarrSettings>();
    public DbSet<LibrarySettings> LibrarySettings => Set<LibrarySettings>();
    public DbSet<IndexerSettings> IndexerSettings => Set<IndexerSettings>();
    public DbSet<DownloadClientSettings> DownloadClientSettings => Set<DownloadClientSettings>();
    public DbSet<NotificationSettings> NotificationSettings => Set<NotificationSettings>();
    public DbSet<SmtpSettings> SmtpSettings => Set<SmtpSettings>();
    public DbSet<BookRequest> Requests => Set<BookRequest>();
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<ReadingListEntry> ReadingListEntries => Set<ReadingListEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.RegisterAllInVogenEfCoreConverters();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InkarrDbContext).Assembly);
    }
}
