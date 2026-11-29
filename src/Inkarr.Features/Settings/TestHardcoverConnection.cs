using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class TestHardcoverConnection
{
    public sealed record Request(string? Token);

    public sealed record Response(string Username);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var token = request.Token?.Trim();
            if (string.IsNullOrEmpty(token))
            {
                var settings = await db.CatalogSettings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(static c => c.Id == CatalogSettings.SingletonId, cancellationToken);
                if (settings is not null && !string.IsNullOrEmpty(settings.HardcoverTokenProtected))
                {
                    token = secrets.Unprotect(settings.HardcoverTokenProtected);
                }
            }

            if (string.IsNullOrEmpty(token))
            {
                return Error.Validation("hardcover.token_required", "Enter a Hardcover API token first.");
            }

            var result = await catalog.TestHardcoverAsync(token, cancellationToken);
            if (result.IsError)
            {
                return result.Errors;
            }

            return new Response(result.Value);
        }
    }
}
