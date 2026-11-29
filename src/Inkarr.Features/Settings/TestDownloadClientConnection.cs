using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class TestDownloadClientConnection
{
    public sealed record Request(
        string ClientKind,
        string ServerAddress,
        string Username,
        string? Secret,
        string Category);

    public sealed record Response(DownloadClientTestResult Result);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IDownloadClientRouter router,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var created = DownloadClientSettings.CreateDefault(request.ClientKind, 1, now);
            if (created.IsError)
            {
                return created.Errors;
            }

            var kind = created.Value.ClientKind;
            var stored = await db.DownloadClientSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClientKind == kind, cancellationToken);

            var secret = !string.IsNullOrWhiteSpace(request.Secret)
                ? request.Secret.Trim()
                : !string.IsNullOrEmpty(stored?.SecretProtected)
                    ? secrets.Unprotect(stored.SecretProtected)
                    : string.Empty;

            var updated = created.Value.Update(true, 1, request.ServerAddress, request.Username, string.Empty, request.Category, string.Empty, string.Empty, now);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            var res = await router.TestAsync(new DownloadClientRuntimeConfig(created.Value, secret), cancellationToken);
            return res.IsError ? res.Errors : new Response(res.Value);
        }
    }
}
