using ErrorOr;

namespace Inkarr.Infrastructure.Notifications;

public interface INotificationService
{
    Task NotifyAsync(
        NotificationRuntimeConfig config,
        NotificationEvent notification,
        CancellationToken cancellationToken);

    Task<ErrorOr<Success>> TestDiscordAsync(string webhookAddress, CancellationToken cancellationToken);

    Task<ErrorOr<Success>> TestNtfyAsync(
        string serverAddress,
        string topic,
        string token,
        CancellationToken cancellationToken);
}
