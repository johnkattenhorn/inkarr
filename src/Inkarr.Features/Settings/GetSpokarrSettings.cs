using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetSpokarrSettings
{
    public sealed record Request;

    public sealed record Response(
        bool Enabled,
        string ServerAddress,
        string PublicAddress,
        string Username,
        bool HasPassword,
        bool AllowMemberRequests);

    public sealed class Handler(InkarrDbContext db, TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var s = await db.SpokarrSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static x => x.Id == SpokarrSettings.SingletonId, cancellationToken)
                ?? SpokarrSettings.CreateDefault(clock.GetUtcNow());

            return new Response(
                s.Enabled,
                s.ServerAddress,
                s.PublicAddress,
                s.Username,
                HasPassword: !string.IsNullOrEmpty(s.PasswordProtected),
                s.AllowMemberRequests);
        }
    }
}
