using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class TestChaptarrConnection
{
    public sealed record Request(string ServerAddress, string? ApiKey);

    public sealed record Response(ChaptarrTestResult Result);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IChaptarrClient chaptarr) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var address = request.ServerAddress.Trim();
            var key = request.ApiKey?.Trim();
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(address))
            {
                var stored = await db.ChaptarrSettings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(static c => c.Id == ChaptarrSettings.SingletonId, cancellationToken);
                if (string.IsNullOrEmpty(address))
                {
                    address = stored?.ServerAddress ?? string.Empty;
                }

                if (string.IsNullOrEmpty(key) && stored is not null && !string.IsNullOrEmpty(stored.ApiKeyProtected))
                {
                    key = secrets.Unprotect(stored.ApiKeyProtected);
                }
            }

            if (string.IsNullOrEmpty(address) || string.IsNullOrEmpty(key))
            {
                return Error.Validation("chaptarr.incomplete", "Chaptarr URL and API key are required.");
            }

            var tested = await chaptarr.TestConnectionAsync(address, key, cancellationToken);
            if (tested.IsError)
            {
                return tested.Errors;
            }

            return new Response(tested.Value);
        }
    }
}
