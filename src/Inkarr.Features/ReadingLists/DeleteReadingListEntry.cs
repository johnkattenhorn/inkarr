using ErrorOr;
using Inkarr.Domain.ReadingLists;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.ReadingLists;

public static class DeleteReadingListEntry
{
    public sealed record Request(ReadingListEntryId Id, UserSummary Actor);

    public sealed record Response(bool Deleted);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var entry = await db.ReadingListEntries
                .AsTracking()
                .FirstOrDefaultAsync(e => e.Id == request.Id, cancellationToken);
            if (entry is null)
            {
                return Error.NotFound("reading_list.not_found", "Reading list entry not found.");
            }

            if (entry.UserId != request.Actor.Id && !request.Actor.IsAdmin)
            {
                return Error.Forbidden("reading_list.forbidden", "Cannot remove another user's reading list entry.");
            }

            db.ReadingListEntries.Remove(entry);
            await db.SaveChangesAsync(cancellationToken);
            return new Response(true);
        }
    }
}
