using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class IndexerSettingsConfiguration : IEntityTypeConfiguration<IndexerSettings>
{
    public void Configure(EntityTypeBuilder<IndexerSettings> builder)
    {
        builder.ToTable("indexer_settings");
        builder.HasKey(static s => s.Id);
        builder.Property(static s => s.ProwlarrAddress).HasMaxLength(500);
        builder.Property(static s => s.ProwlarrApiKeyProtected).HasMaxLength(2000);
        builder.Property(static s => s.ProwlarrCategories).HasMaxLength(120);
        builder.Property(static s => s.NewznabAddress).HasMaxLength(500);
        builder.Property(static s => s.NewznabApiKeyProtected).HasMaxLength(2000);
        builder.Property(static s => s.NewznabCategories).HasMaxLength(120);
    }
}
