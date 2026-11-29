using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class OidcSettingsConfiguration : IEntityTypeConfiguration<OidcSettings>
{
    public void Configure(EntityTypeBuilder<OidcSettings> builder)
    {
        builder.ToTable("oidc_settings");
        builder.HasKey(static o => o.Id);

        builder.Property(static o => o.Issuer).HasMaxLength(512);
        builder.Property(static o => o.ClientId).HasMaxLength(256);
        builder.Property(static o => o.ClientSecretProtected).HasMaxLength(2048);
        builder.Property(static o => o.ButtonLabel).HasMaxLength(40);
        builder.Property(static o => o.UsernameClaim).HasMaxLength(80);
    }
}
