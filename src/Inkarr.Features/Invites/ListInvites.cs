using ErrorOr;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Invites;

public static class ListInvites
{
    public sealed record Request;

    public sealed record InviteRow(
        InviteId Id,
        string Label,
        DateTimeOffset CreatedAt,
        DateTimeOffset ExpiresAt,
        int? MaxUses,
        int UsesCount,
        bool IsRevoked,
        bool IsUsable);

    public sealed record Response(IReadOnlyList<InviteRow> Invites);

    public sealed class Handler(InkarrDbContext db, TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var items = await db.Invites
                .AsNoTracking()
                .ToListAsync(cancellationToken);
            items.Sort(static (a, b) => b.CreatedAt.CompareTo(a.CreatedAt));

            var rows = items.Select(i => new InviteRow(
                i.Id,
                i.Label,
                i.CreatedAt,
                i.ExpiresAt,
                i.MaxUses,
                i.UsesCount,
                i.IsRevoked,
                i.IsUsable(now))).ToArray();

            return new Response(rows);
        }
    }
}
