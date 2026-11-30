using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class SpokarrSettingsConfiguration : IEntityTypeConfiguration<SpokarrSettings>
{
    public void Configure(EntityTypeBuilder<SpokarrSettings> builder)
    {
        builder.ToTable("spokarr_settings");
        builder.HasKey(static s => s.Id);

        builder.Property(static s => s.ServerAddress).HasMaxLength(512);
        builder.Property(static s => s.PublicAddress).HasMaxLength(512);
        builder.Property(static s => s.Username).HasMaxLength(128);
        builder.Property(static s => s.PasswordProtected).HasMaxLength(2048);
    }
}
