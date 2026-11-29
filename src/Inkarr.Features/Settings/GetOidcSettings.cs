using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetOidcSettings
{
    public sealed record Request;

    public sealed record Response(
        bool Enabled,
        string Issuer,
        string ClientId,
        bool HasClientSecret,
        string ButtonLabel,
        string UsernameClaim,
        bool HidePasswordForm,
        bool AutoLaunch);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var settings = await db.OidcSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static o => o.Id == OidcSettings.SingletonId, cancellationToken);

            if (settings is null)
            {
                return new Response(
                    Enabled: false,
                    Issuer: string.Empty,
                    ClientId: string.Empty,
                    HasClientSecret: false,
                    ButtonLabel: "SSO",
                    UsernameClaim: "preferred_username",
                    HidePasswordForm: false,
                    AutoLaunch: false);
            }

            return new Response(
                settings.Enabled,
                settings.Issuer,
                settings.ClientId,
                HasClientSecret: !string.IsNullOrEmpty(settings.ClientSecretProtected),
                settings.ButtonLabel,
                settings.UsernameClaim,
                settings.HidePasswordForm,
                settings.AutoLaunch);
        }
    }
}
