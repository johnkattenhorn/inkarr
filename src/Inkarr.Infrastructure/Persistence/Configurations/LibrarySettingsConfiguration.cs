using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class LibrarySettingsConfiguration : IEntityTypeConfiguration<LibrarySettings>
{
    public void Configure(EntityTypeBuilder<LibrarySettings> builder)
    {
        builder.ToTable("library_settings");
        builder.HasKey(static l => l.Id);

        builder.Property(static l => l.Provider).HasMaxLength(32);
        builder.Property(static l => l.ServerAddress).HasMaxLength(512);
        builder.Property(static l => l.PublicAddress).HasMaxLength(512);
        builder.Property(static l => l.Username).HasMaxLength(128);
        builder.Property(static l => l.ApiKeyProtected).HasMaxLength(2048);
        builder.Property(static l => l.LibraryId).HasMaxLength(128);
    }
}
