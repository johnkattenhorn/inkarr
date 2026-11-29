using ErrorOr;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Follows;

public static class ListFollows
{
    public sealed record Request(UserId UserId);

    public sealed record Response(IReadOnlyList<FollowDto> Follows);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var items = await db.Follows
                .AsNoTracking()
                .Where(f => f.UserId == request.UserId)
                .ToListAsync(cancellationToken);

            items.Sort(static (a, b) => string.Compare(a.TargetName, b.TargetName, StringComparison.OrdinalIgnoreCase));
            return new Response([.. items.Select(FollowDto.From)]);
        }
    }
}
