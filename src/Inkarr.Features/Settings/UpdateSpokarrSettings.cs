using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateSpokarrSettings
{
    public sealed record Request(
        bool Enabled,
        string ServerAddress,
        string PublicAddress,
        string Username,
        string? Password,
        bool ClearPassword,
        bool AllowMemberRequests);

    public sealed record Response(GetSpokarrSettings.Response Settings);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var settings = await db.SpokarrSettings
                .AsTracking()
                .FirstOrDefaultAsync(static s => s.Id == SpokarrSettings.SingletonId, cancellationToken);

            var isNew = settings is null;
            settings ??= SpokarrSettings.CreateDefault(now);

            string? protectedPassword = null;
            if (request.ClearPassword)
            {
                protectedPassword = string.Empty;
            }
            else if (!string.IsNullOrEmpty(request.Password))
            {
                protectedPassword = secrets.Protect(request.Password);
            }

            var updated = settings.Update(
                request.Enabled,
                request.ServerAddress,
                request.PublicAddress,
                request.Username,
                protectedPassword,
                request.AllowMemberRequests,
                now);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            if (isNew)
            {
                db.SpokarrSettings.Add(settings);
            }

            await db.SaveChangesAsync(cancellationToken);

            return new Response(new GetSpokarrSettings.Response(
                settings.Enabled,
                settings.ServerAddress,
                settings.PublicAddress,
                settings.Username,
                HasPassword: !string.IsNullOrEmpty(settings.PasswordProtected),
                settings.AllowMemberRequests));
        }
    }
}
