using Inkarr.Domain.Settings;

namespace Inkarr.Infrastructure.Notifications;

public sealed record NotificationRuntimeConfig(
    NotificationSettings Settings,
    string DiscordWebhookAddress,
    string NtfyToken);
