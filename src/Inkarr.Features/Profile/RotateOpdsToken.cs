using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Profile;

public static class RotateOpdsToken
{
    public sealed record Request(UserId UserId);

    public sealed record Response(
        string Token,
        GetMyReaderProfile.Response Profile);

    public sealed class Handler(
        InkarrDbContext db,
        ITokenGenerator tokens,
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

            var now = clock.GetUtcNow();
            var profile = await db.ReaderProfiles
                .AsTracking()
                .FirstOrDefaultAsync(p => p.UserId == request.UserId, cancellationToken);
            var isNew = profile is null;
            profile ??= UserReaderProfile.Create(request.UserId, now);

            var rawToken = tokens.GenerateOpaqueToken(32);
            var hash = tokens.ComputeSha256Hex(rawToken);
            var setResult = profile.SetOpdsTokenHash(hash, now);
            if (setResult.IsError)
            {
                return setResult.Errors;
            }

            if (isNew)
            {
                db.ReaderProfiles.Add(profile);
            }

            await db.SaveChangesAsync(cancellationToken);

            var smtp = await db.SmtpSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static s => s.Id == SmtpSettings.SingletonId, cancellationToken);

            return new Response(
                rawToken,
                GetMyReaderProfile.Handler.BuildResponse(user, profile, smtp));
        }
    }
}
