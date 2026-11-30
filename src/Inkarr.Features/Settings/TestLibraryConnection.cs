using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class TestLibraryConnection
{
    public sealed record Request(
        string Provider,
        string ServerAddress,
        string PublicAddress,
        string? ApiKey,
        string LibraryId,
        string? Username = null);

    public sealed record Response(LibraryTestResult Result);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ILibraryService library,
        LibraryPathOptions pathOptions,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var key = request.ApiKey?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(key))
            {
                var stored = await db.LibrarySettings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(static l => l.Id == LibrarySettings.SingletonId, cancellationToken);
                if (stored is not null && !string.IsNullOrEmpty(stored.ApiKeyProtected))
                {
                    key = secrets.Unprotect(stored.ApiKeyProtected);
                }
            }

            var temp = LibrarySettings.CreateDefault(clock.GetUtcNow());
            var updated = temp.Update(
                request.Provider,
                request.ServerAddress,
                request.PublicAddress,
                null,
                request.LibraryId,
                clock.GetUtcNow(),
                request.Username ?? string.Empty);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            var cfg = new LibraryRuntimeConfig(key, pathOptions.LibraryDirectory, temp);
            var tested = await library.TestConnectionAsync(cfg, cancellationToken);
            if (tested.IsError)
            {
                return tested.Errors;
            }

            return new Response(tested.Value);
        }
    }
}
