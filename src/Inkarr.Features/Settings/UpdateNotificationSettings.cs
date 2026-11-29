using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateNotificationSettings
{
    public sealed record Request(
        bool DiscordEnabled,
        string? DiscordWebhookAddress,
        bool ClearDiscordWebhook,
        bool NtfyEnabled,
        string NtfyAddress,
        string NtfyTopic,
        string? NtfyToken,
        bool ClearNtfyToken,
        bool NotifyOnRequest,
        bool NotifyOnAvailable,
        bool NotifyOnFailed);

    public sealed record Response(GetNotificationSettings.Response Settings);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var settings = await db.NotificationSettings
                .AsTracking()
                .FirstOrDefaultAsync(static n => n.Id == NotificationSettings.SingletonId, cancellationToken);

            if (settings is null)
            {
                settings = NotificationSettings.CreateDefault(now);
                db.NotificationSettings.Add(settings);
            }

            var webhookProtected = request.ClearDiscordWebhook
                ? string.Empty
                : !string.IsNullOrWhiteSpace(request.DiscordWebhookAddress)
                    ? secrets.Protect(request.DiscordWebhookAddress.Trim())
                    : null;

            var ntfyProtected = request.ClearNtfyToken
                ? string.Empty
                : !string.IsNullOrWhiteSpace(request.NtfyToken)
                    ? secrets.Protect(request.NtfyToken.Trim())
                    : null;

            var updated = settings.Update(
                request.DiscordEnabled,
                webhookProtected,
                request.NtfyEnabled,
                request.NtfyAddress,
                request.NtfyTopic,
                ntfyProtected,
                request.NotifyOnRequest,
                request.NotifyOnAvailable,
                request.NotifyOnFailed,
                now);

            if (updated.IsError)
            {
                return updated.Errors;
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(GetNotificationSettings.Handler.From(settings));
        }
    }
}
