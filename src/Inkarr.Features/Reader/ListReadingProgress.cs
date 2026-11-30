using ErrorOr;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Reader;

public static class ListReadingProgress
{
    public sealed record Request(UserId ActorId, int Limit = 20);

    public sealed record Response(IReadOnlyList<ReadingProgressDto> Items);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var limit = Math.Clamp(request.Limit, 1, 50);
            var rows = await db.ReadingProgress
                .AsNoTracking()
                .Where(p => p.UserId == request.ActorId)
                .ToListAsync(cancellationToken);

            // SQLite does not support ORDER BY on DateTimeOffset columns; sort in memory.
            List<ReadingProgressDto> ordered =
            [
                .. rows
                    .OrderByDescending(static r => r.UpdatedAt)
                    .Take(limit)
                    .Select(ReadingProgressDto.From),
            ];

            return new Response(ordered);
        }
    }
}
