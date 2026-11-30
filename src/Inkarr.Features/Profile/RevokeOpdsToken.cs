using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Profile;

public static class RevokeOpdsToken
{
    public sealed record Request(UserId UserId);

    public sealed record Response(GetMyReaderProfile.Response Profile);

    public sealed class Handler(
        InkarrDbContext db,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var user = await db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);
            if (user is null)
            {
                return Error.NotFound("user.not_found", "User account not found.");
            }

            var profile = await db.ReaderProfiles
                .AsTracking()
                .FirstOrDefaultAsync(p => p.UserId == request.UserId, cancellationToken);
            if (profile is not null)
            {
                profile.RevokeOpdsToken(clock.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
            }

            var smtp = await db.SmtpSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static s => s.Id == SmtpSettings.SingletonId, cancellationToken);

            return new Response(GetMyReaderProfile.Handler.BuildResponse(user, profile, smtp));
        }
    }
}
