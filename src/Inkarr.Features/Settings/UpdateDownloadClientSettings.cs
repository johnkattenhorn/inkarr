using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateDownloadClientSettings
{
    public sealed record Request(
        string ClientKind,
        bool Enabled,
        int Priority,
        string ServerAddress,
        string Username,
        string? Secret,
        bool ClearSecret,
        string Category,
        string PathFrom,
        string PathTo);

    public sealed record Response(DownloadClientDto Client);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var defaultOrErr = DownloadClientSettings.CreateDefault(request.ClientKind, request.Priority, now);
            if (defaultOrErr.IsError)
            {
                return defaultOrErr.Errors;
            }

            var kind = defaultOrErr.Value.ClientKind;
            var entity = await db.DownloadClientSettings
                .AsTracking()
                .FirstOrDefaultAsync(c => c.ClientKind == kind, cancellationToken);

            if (entity is null)
            {
                entity = defaultOrErr.Value;
                db.DownloadClientSettings.Add(entity);
            }

            var secretProtected = request.ClearSecret
                ? string.Empty
                : !string.IsNullOrWhiteSpace(request.Secret)
                    ? secrets.Protect(request.Secret.Trim())
                    : null;

            var updated = entity.Update(
                request.Enabled,
                request.Priority,
                request.ServerAddress,
                request.Username,
                secretProtected,
                request.Category,
                request.PathFrom,
                request.PathTo,
                now);

            if (updated.IsError)
            {
                return updated.Errors;
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(DownloadClientDto.From(entity));
        }
    }
}
