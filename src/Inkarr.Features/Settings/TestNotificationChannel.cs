using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Notifications;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class TestNotificationChannel
{
    public sealed record Request(
        string Channel,
        string? DiscordWebhookAddress,
        string NtfyAddress,
        string NtfyTopic,
        string? NtfyToken);

    public sealed record Response(string Summary);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        INotificationService notifications) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var stored = await db.NotificationSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static n => n.Id == NotificationSettings.SingletonId, cancellationToken);

            var channel = request.Channel.Trim().ToUpperInvariant();
            if (string.Equals(channel, "DISCORD", StringComparison.Ordinal))
            {
                var webhook = !string.IsNullOrWhiteSpace(request.DiscordWebhookAddress)
                    ? request.DiscordWebhookAddress.Trim()
                    : !string.IsNullOrEmpty(stored?.DiscordWebhookProtected)
                        ? secrets.Unprotect(stored.DiscordWebhookProtected)
                        : string.Empty;

                var res = await notifications.TestDiscordAsync(webhook, cancellationToken);
                return res.IsError ? res.Errors : new Response("Test message delivered to Discord.");
            }

            if (string.Equals(channel, "NTFY", StringComparison.Ordinal))
            {
                var token = !string.IsNullOrWhiteSpace(request.NtfyToken)
                    ? request.NtfyToken.Trim()
                    : !string.IsNullOrEmpty(stored?.NtfyTokenProtected)
                        ? secrets.Unprotect(stored.NtfyTokenProtected)
                        : string.Empty;

                var res = await notifications.TestNtfyAsync(request.NtfyAddress, request.NtfyTopic, token, cancellationToken);
                return res.IsError ? res.Errors : new Response($"Test push delivered to ntfy topic '{request.NtfyTopic}'.");
            }

            return Error.Validation("notify.invalid_channel", "Channel must be Discord or ntfy.");
        }
    }
}
