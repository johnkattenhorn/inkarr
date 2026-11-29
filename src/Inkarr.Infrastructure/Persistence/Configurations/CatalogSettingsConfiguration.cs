using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class CatalogSettingsConfiguration : IEntityTypeConfiguration<CatalogSettings>
{
    public void Configure(EntityTypeBuilder<CatalogSettings> builder)
    {
        builder.ToTable("catalog_settings");
        builder.HasKey(static c => c.Id);

        builder.Property(static c => c.HardcoverTokenProtected).HasMaxLength(2048);
        builder.Property(static c => c.GoogleBooksApiKeyProtected).HasMaxLength(2048);
        builder.Property(static c => c.ContentLanguage).HasMaxLength(16);
        builder.Property(static c => c.DiscoverGenresCsv).HasMaxLength(1024);
        builder.Property(static c => c.HiddenGenresCsv).HasMaxLength(2048);
    }
}
