using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Companion;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class TestSpokarrConnection
{
    public sealed record Request(
        string ServerAddress,
        string PublicAddress,
        string Username,
        string? Password);

    public sealed record Response(SpokarrTestResult Result);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ISpokarrCompanionClient spokarr) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var address = request.ServerAddress.Trim().TrimEnd('/');
            var publicAddress = request.PublicAddress.Trim().TrimEnd('/');
            var username = request.Username.Trim();
            var password = request.Password;

            if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(address) || string.IsNullOrEmpty(username))
            {
                var stored = await db.SpokarrSettings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(static s => s.Id == SpokarrSettings.SingletonId, cancellationToken);

                if (string.IsNullOrEmpty(address))
                {
                    address = stored?.ServerAddress ?? string.Empty;
                }

                if (string.IsNullOrEmpty(publicAddress))
                {
                    publicAddress = stored?.PublicAddress ?? string.Empty;
                }

                if (string.IsNullOrEmpty(username))
                {
                    username = stored?.Username ?? string.Empty;
                }

                if (string.IsNullOrEmpty(password) && stored is not null && !string.IsNullOrEmpty(stored.PasswordProtected))
                {
                    password = secrets.Unprotect(stored.PasswordProtected);
                }
            }

            if (string.IsNullOrEmpty(address) || string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
            {
                return Error.Validation("spokarr.incomplete", "Spokarr URL, username, and password are required.");
            }

            var config = new SpokarrRuntimeConfig(address, publicAddress, username, password);
            var tested = await spokarr.TestAsync(config, cancellationToken);
            if (tested.IsError)
            {
                return tested.Errors;
            }

            return new Response(tested.Value);
        }
    }
}
