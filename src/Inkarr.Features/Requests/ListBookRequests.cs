using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class ListBookRequests
{
    public sealed record Request(UserSummary Actor, string? StatusFilter);

    public sealed record Response(IReadOnlyList<RequestDto> Requests);

    public sealed class Handler(
        InkarrDbContext db,
        LibraryPathOptions libraryPath) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var query = db.Requests.AsNoTracking();
            if (!request.Actor.ManageRequests)
            {
                var actorId = request.Actor.Id;
                query = query.Where(r => r.RequestedBy == actorId);
            }

            if (!string.IsNullOrWhiteSpace(request.StatusFilter)
                && Enum.TryParse<RequestStatus>(request.StatusFilter.Trim(), ignoreCase: true, out var status))
            {
                query = query.Where(r => r.Status == status);
            }

            var items = await query.ToListAsync(cancellationToken);
            items.Sort(static (a, b) => b.UpdatedAt.CompareTo(a.UpdatedAt));

            var usernames = await db.Users
                .AsNoTracking()
                .ToDictionaryAsync(static u => u.Id, static u => u.Username, cancellationToken);

            var rows = items.Select(r => RequestDto.From(
                r,
                usernames.GetValueOrDefault(r.RequestedBy, "Unknown"),
                r.DecidedBy.HasValue ? usernames.GetValueOrDefault(r.DecidedBy.Value) : null,
                libraryPath.LibraryDirectory)).ToArray();

            return new Response(rows);
        }
    }
}
