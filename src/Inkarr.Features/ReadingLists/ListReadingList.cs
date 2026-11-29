using ErrorOr;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.ReadingLists;

public static class ListReadingList
{
    public sealed record Request(UserId UserId);

    public sealed record Response(IReadOnlyList<ReadingListEntryDto> Entries);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var items = await db.ReadingListEntries
                .AsNoTracking()
                .Where(e => e.UserId == request.UserId)
                .ToListAsync(cancellationToken);

            items.Sort(static (a, b) => b.LastSyncedAt.CompareTo(a.LastSyncedAt));
            return new Response([.. items.Select(ReadingListEntryDto.From)]);
        }
    }
}
