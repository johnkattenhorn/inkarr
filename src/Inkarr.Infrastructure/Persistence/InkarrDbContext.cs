using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Infrastructure.Persistence;

public sealed class InkarrDbContext(DbContextOptions<InkarrDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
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
