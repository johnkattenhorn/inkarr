using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Profile;

public static class UpdateMyReaderProfile
{
    public sealed record Request(UserId UserId, EbookFormat PreferredFormat);

    public sealed record Response(GetMyReaderProfile.Response Profile);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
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
            await db.SaveChangesAsync(cancellationToken);

            var profile = await db.ReaderProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == request.UserId, cancellationToken);

            return new Response(new GetMyReaderProfile.Response(
                user.Username,
                user.PreferredFormat,
                HasOpdsToken: profile?.HasOpdsToken ?? false,
                OpdsTokenCreatedAt: profile?.OpdsTokenCreatedAt));
        }
    }
}
