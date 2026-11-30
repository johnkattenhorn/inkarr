using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateLibrarySettings
{
    public sealed record Request(
        string Provider,
        string ServerAddress,
        string PublicAddress,
        string? ApiKey,
        bool ClearApiKey,
        string LibraryId,
        string? Username = null);

    public sealed record Response(GetLibrarySettings.Response Settings);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ILibraryService library,
        LibraryPathOptions pathOptions,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var settings = await db.LibrarySettings
                .AsTracking()
                .FirstOrDefaultAsync(static l => l.Id == LibrarySettings.SingletonId, cancellationToken);

            var isNew = settings is null;
            settings ??= LibrarySettings.CreateDefault(now);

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
                request.Provider,
                request.ServerAddress,
                request.PublicAddress,
                protectedKey,
                request.LibraryId,
                now,
                request.Username ?? string.Empty);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            if (isNew)
            {
                db.LibrarySettings.Add(settings);
            }

            await db.SaveChangesAsync(cancellationToken);
            library.InvalidateCache();

            return new Response(new GetLibrarySettings.Response(
                settings.Provider,
                settings.ServerAddress,
                settings.PublicAddress,
                settings.Username,
                HasApiKey: !string.IsNullOrEmpty(settings.ApiKeyProtected),
                settings.LibraryId,
                pathOptions.LibraryDirectory));
        }
    }
}
