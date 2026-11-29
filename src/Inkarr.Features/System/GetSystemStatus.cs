using System.Reflection;
using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.System;

public static class GetSystemStatus
{
    private static readonly string AppVersion =
        typeof(GetSystemStatus).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?.Split('+', 2)[0]
        ?? "0.1.0";

    public sealed record Request(UserSummary? CurrentUser = null);

    public sealed record SsoInfo(string ButtonLabel, bool HidePasswordForm, bool AutoLaunch);

    public sealed record Response(
        string Version,
        bool SetupRequired,
        int RequestCount,
        UserSummary? User,
        SsoInfo? Sso);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var hasOwner = await db.Users
                .AsNoTracking()
                .AnyAsync(static u => u.Role == UserRole.Owner, cancellationToken);

            var requestCount = await db.Requests
                .AsNoTracking()
                .CountAsync(cancellationToken);

            SsoInfo? sso = null;
            if (hasOwner)
            {
                var oidc = await db.OidcSettings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(static o => o.Id == OidcSettings.SingletonId, cancellationToken);
                if (oidc is { Enabled: true })
                {
                    sso = new SsoInfo(oidc.ButtonLabel, oidc.HidePasswordForm, oidc.AutoLaunch);
                }
            }

            return new Response(AppVersion, !hasOwner, requestCount, request.CurrentUser, sso);
        }
    }
}
