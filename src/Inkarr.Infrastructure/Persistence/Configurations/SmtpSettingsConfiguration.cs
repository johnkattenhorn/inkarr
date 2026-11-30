using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class SmtpSettingsConfiguration : IEntityTypeConfiguration<SmtpSettings>
{
    public void Configure(EntityTypeBuilder<SmtpSettings> builder)
    {
        builder.ToTable("smtp_settings");
        builder.HasKey(static s => s.Id);

        builder.Property(static s => s.Host).HasMaxLength(256);
        builder.Property(static s => s.SecurityMode).HasMaxLength(32);
        builder.Property(static s => s.Username).HasMaxLength(256);
        builder.Property(static s => s.PasswordProtected).HasMaxLength(2048);
        builder.Property(static s => s.FromAddress).HasMaxLength(256);
        builder.Property(static s => s.FromName).HasMaxLength(128);
    }
}
