using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Users;

public static class ListUsers
{
    public sealed record Request;

    public sealed record UserRow(
        UserSummary User,
        int RequestCount,
        int AvailableCount);

    public sealed record Response(IReadOnlyList<UserRow> Users);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var users = await db.Users
                .AsNoTracking()
                .OrderByDescending(static u => u.Role)
                .ThenBy(static u => u.Username)
                .ToListAsync(cancellationToken);

            var stats = await db.Requests
                .AsNoTracking()
                .GroupBy(static r => r.RequestedBy)
                .Select(static g => new
                {
                    UserId = g.Key,
                    Total = g.Count(),
                    Available = g.Count(r => r.Status == RequestStatus.Available),
                })
                .ToDictionaryAsync(static x => x.UserId, cancellationToken);

            var rows = users.Select(u =>
            {
                stats.TryGetValue(u.Id, out var s);
                return new UserRow(UserSummary.From(u), s?.Total ?? 0, s?.Available ?? 0);
            }).ToArray();

            return new Response(rows);
        }
    }
}
