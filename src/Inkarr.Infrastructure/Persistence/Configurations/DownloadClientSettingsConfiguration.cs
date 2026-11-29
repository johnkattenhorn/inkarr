using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class DownloadClientSettingsConfiguration : IEntityTypeConfiguration<DownloadClientSettings>
{
    public void Configure(EntityTypeBuilder<DownloadClientSettings> builder)
    {
        builder.ToTable("download_client_settings");
        builder.HasKey(static s => s.ClientKind);
        builder.Property(static s => s.ClientKind).HasMaxLength(32);
        builder.Property(static s => s.Protocol).HasMaxLength(16);
        builder.Property(static s => s.ServerAddress).HasMaxLength(500);
        builder.Property(static s => s.Username).HasMaxLength(120);
        builder.Property(static s => s.SecretProtected).HasMaxLength(2000);
        builder.Property(static s => s.Category).HasMaxLength(64);
        builder.Property(static s => s.PathFrom).HasMaxLength(500);
        builder.Property(static s => s.PathTo).HasMaxLength(500);
    }
}
