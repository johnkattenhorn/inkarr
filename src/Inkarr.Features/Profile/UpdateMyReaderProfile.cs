using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Settings;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Profile;

public static class UpdateMyReaderProfile
{
    public sealed record Request(
        UserId UserId,
        EbookFormat PreferredFormat,
        string? KindleEmail = null,
        bool AutoSendToKindle = false,
        bool UpdateKindleSettings = false);

    public sealed record Response(GetMyReaderProfile.Response Profile);

    public sealed class Handler(
        InkarrDbContext db,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var user = await db.Users
                .AsTracking()
                .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken);
            if (user is null)
            {
                return Error.NotFound("user.not_found", "User account not found.");
            }

            user.SetPreferredFormat(request.PreferredFormat);

            var profile = await db.ReaderProfiles
                .AsTracking()
                .FirstOrDefaultAsync(p => p.UserId == request.UserId, cancellationToken);

            if (request.UpdateKindleSettings)
            {
                var now = clock.GetUtcNow();
                var isNew = profile is null;
                profile ??= UserReaderProfile.Create(request.UserId, now);
                var updated = profile.UpdateKindle(request.KindleEmail, request.AutoSendToKindle, now);
                if (updated.IsError)
                {
                    return updated.Errors;
                }

                if (isNew)
                {
                    db.ReaderProfiles.Add(profile);
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            var smtp = await db.SmtpSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static s => s.Id == SmtpSettings.SingletonId, cancellationToken);

            return new Response(GetMyReaderProfile.Handler.BuildResponse(user, profile, smtp));
        }
    }
}
