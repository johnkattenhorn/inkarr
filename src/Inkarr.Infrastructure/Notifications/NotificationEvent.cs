namespace Inkarr.Infrastructure.Notifications;

public sealed record NotificationEvent(
    string Kind,
    string Title,
    string Message,
    string? Link);
