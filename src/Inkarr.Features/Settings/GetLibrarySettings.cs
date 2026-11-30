using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetLibrarySettings
{
    public sealed record Request;

    public sealed record Response(
        string Provider,
        string ServerAddress,
        string PublicAddress,
        string Username,
        bool HasApiKey,
        string LibraryId,
        string LibraryDirectory);

    public sealed class Handler(
        InkarrDbContext db,
        LibraryPathOptions pathOptions,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var s = await db.LibrarySettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static l => l.Id == LibrarySettings.SingletonId, cancellationToken)
                ?? LibrarySettings.CreateDefault(clock.GetUtcNow());

            return new Response(
                s.Provider,
                s.ServerAddress,
                s.PublicAddress,
                s.Username,
                HasApiKey: !string.IsNullOrEmpty(s.ApiKeyProtected),
                s.LibraryId,
                pathOptions.LibraryDirectory);
        }
    }
}
