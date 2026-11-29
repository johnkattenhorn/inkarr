using Inkarr.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inkarr.Infrastructure.Persistence.Configurations;

internal sealed class NotificationSettingsConfiguration : IEntityTypeConfiguration<NotificationSettings>
{
    public void Configure(EntityTypeBuilder<NotificationSettings> builder)
    {
        builder.ToTable("notification_settings");
        builder.HasKey(static n => n.Id);
        builder.Property(static n => n.DiscordWebhookProtected).HasMaxLength(2000);
        builder.Property(static n => n.NtfyAddress).HasMaxLength(500);
        builder.Property(static n => n.NtfyTopic).HasMaxLength(120);
        builder.Property(static n => n.NtfyTokenProtected).HasMaxLength(2000);
    }
}
