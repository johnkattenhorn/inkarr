using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateChaptarrSettings
{
    public sealed record Request(
        bool Enabled,
        string ServerAddress,
        string? ApiKey,
        bool ClearApiKey,
        string RootFolderPath,
        int? QualityProfileId,
        int? MetadataProfileId,
        string PathFrom,
        string PathTo);

    public sealed record Response(GetChaptarrSettings.Response Settings);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var settings = await db.ChaptarrSettings
                .AsTracking()
                .FirstOrDefaultAsync(static c => c.Id == ChaptarrSettings.SingletonId, cancellationToken);

            var isNew = settings is null;
            settings ??= ChaptarrSettings.CreateDefault(now);

            string? protectedKey = null;
            if (request.ClearApiKey)
            {
                protectedKey = string.Empty;
            }
            else if (!string.IsNullOrWhiteSpace(request.ApiKey))
            {
                protectedKey = secrets.Protect(request.ApiKey.Trim());
            }

            var updated = settings.Update(
                request.Enabled,
                request.ServerAddress,
                protectedKey,
                request.RootFolderPath,
                request.QualityProfileId,
                request.MetadataProfileId,
                request.PathFrom,
                request.PathTo,
                now);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            if (isNew)
            {
                db.ChaptarrSettings.Add(settings);
            }

            await db.SaveChangesAsync(cancellationToken);

            return new Response(new GetChaptarrSettings.Response(
                settings.Enabled,
                settings.ServerAddress,
                HasApiKey: !string.IsNullOrEmpty(settings.ApiKeyProtected),
                settings.RootFolderPath,
                settings.QualityProfileId,
                settings.MetadataProfileId,
                settings.PathFrom,
                settings.PathTo));
        }
    }
}
