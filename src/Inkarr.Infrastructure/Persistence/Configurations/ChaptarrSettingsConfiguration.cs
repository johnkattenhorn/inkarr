using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class ChaptarrSettingsConfiguration : IEntityTypeConfiguration<ChaptarrSettings>
{
    public void Configure(EntityTypeBuilder<ChaptarrSettings> builder)
    {
        builder.ToTable("chaptarr_settings");
        builder.HasKey(static c => c.Id);

        builder.Property(static c => c.ServerAddress).HasMaxLength(512);
        builder.Property(static c => c.ApiKeyProtected).HasMaxLength(2048);
        builder.Property(static c => c.RootFolderPath).HasMaxLength(512);
        builder.Property(static c => c.PathFrom).HasMaxLength(512);
        builder.Property(static c => c.PathTo).HasMaxLength(512);
    }
}
