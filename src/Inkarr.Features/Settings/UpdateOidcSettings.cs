using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateOidcSettings
{
    public sealed record Request(
        bool Enabled,
        string Issuer,
        string ClientId,
        string? ClientSecret,
        bool ClearClientSecret,
        string ButtonLabel,
        string UsernameClaim,
        bool HidePasswordForm,
        bool AutoLaunch);

    public sealed record Response(GetOidcSettings.Response Settings);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var settings = await db.OidcSettings
                .AsTracking()
                .FirstOrDefaultAsync(static o => o.Id == OidcSettings.SingletonId, cancellationToken);

            var isNew = settings is null;
            settings ??= OidcSettings.CreateDefault(now);

            string? protectedSecret = null;
            if (request.ClearClientSecret)
            {
                protectedSecret = string.Empty;
            }
            else if (!string.IsNullOrEmpty(request.ClientSecret))
            {
                protectedSecret = secrets.Protect(request.ClientSecret);
            }

            var updated = settings.Update(
                request.Enabled,
                request.Issuer,
                request.ClientId,
                protectedSecret,
                request.ButtonLabel,
                request.UsernameClaim,
                request.HidePasswordForm,
                request.AutoLaunch,
                now);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            if (isNew)
            {
                db.OidcSettings.Add(settings);
            }

            await db.SaveChangesAsync(cancellationToken);

            return new Response(new GetOidcSettings.Response(
                settings.Enabled,
                settings.Issuer,
                settings.ClientId,
                HasClientSecret: !string.IsNullOrEmpty(settings.ClientSecretProtected),
                settings.ButtonLabel,
                settings.UsernameClaim,
                settings.HidePasswordForm,
                settings.AutoLaunch));
        }
    }
}
