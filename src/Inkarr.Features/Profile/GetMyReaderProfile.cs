using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Profile;

public static class GetMyReaderProfile
{
    public sealed record Request(UserId UserId);

    public sealed record Response(
        string Username,
        EbookFormat PreferredFormat,
        bool HasOpdsToken,
        DateTimeOffset? OpdsTokenCreatedAt);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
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
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == request.UserId, cancellationToken);

            return new Response(
                user.Username,
                user.PreferredFormat,
                HasOpdsToken: profile?.HasOpdsToken ?? false,
                OpdsTokenCreatedAt: profile?.OpdsTokenCreatedAt);
        }
    }
}
