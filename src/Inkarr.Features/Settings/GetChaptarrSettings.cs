using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetChaptarrSettings
{
    public sealed record Request;

    public sealed record Response(
        bool Enabled,
        string ServerAddress,
        bool HasApiKey,
        string RootFolderPath,
        int? QualityProfileId,
        int? MetadataProfileId,
        string PathFrom,
        string PathTo);

    public sealed class Handler(InkarrDbContext db, TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var s = await db.ChaptarrSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static c => c.Id == ChaptarrSettings.SingletonId, cancellationToken)
                ?? ChaptarrSettings.CreateDefault(clock.GetUtcNow());

            return new Response(
                s.Enabled,
                s.ServerAddress,
                HasApiKey: !string.IsNullOrEmpty(s.ApiKeyProtected),
                s.RootFolderPath,
                s.QualityProfileId,
                s.MetadataProfileId,
                s.PathFrom,
                s.PathTo);
        }
    }
}
