using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetNotificationSettings
{
    public sealed record Request;

    public sealed record Response(
        bool DiscordEnabled,
        bool HasDiscordWebhook,
        bool NtfyEnabled,
        string NtfyAddress,
        string NtfyTopic,
        bool HasNtfyToken,
        bool NotifyOnRequest,
        bool NotifyOnAvailable,
        bool NotifyOnFailed);

    public sealed class Handler(InkarrDbContext db, TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var settings = await db.NotificationSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static n => n.Id == NotificationSettings.SingletonId, cancellationToken)
                ?? NotificationSettings.CreateDefault(clock.GetUtcNow());

            return From(settings);
        }

        internal static Response From(NotificationSettings s) =>
            new(
                s.DiscordEnabled,
                !string.IsNullOrEmpty(s.DiscordWebhookProtected),
                s.NtfyEnabled,
                s.NtfyAddress,
                s.NtfyTopic,
                !string.IsNullOrEmpty(s.NtfyTokenProtected),
                s.NotifyOnRequest,
                s.NotifyOnAvailable,
                s.NotifyOnFailed);
    }
}
