using ErrorOr;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Auth;

public static class LogoutSession
{
    public sealed record Request(string? RawToken);

    public sealed record Response(bool SignedOut);

    public sealed class Handler(
        InkarrDbContext db,
        ITokenGenerator tokens) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(request.RawToken))
            {
                var hash = tokens.ComputeSha256Hex(request.RawToken);
                await db.Sessions
                    .Where(s => s.TokenHash == hash)
                    .ExecuteDeleteAsync(cancellationToken);
            }

            return new Response(SignedOut: true);
        }
    }
}
