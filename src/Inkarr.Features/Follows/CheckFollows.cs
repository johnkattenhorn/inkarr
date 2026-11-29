using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Follows;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Catalog;
using Inkarr.Features.Requests;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Notifications;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Follows;

public static class CheckFollows
{
    public sealed record Request(UserId? OnlyUserId = null);

    public sealed record Response(int CheckedFollows, int NewBooksRequested);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        IChaptarrClient chaptarr,
        IIndexerService indexers,
        IDownloadClientRouter downloadClients,
        INotificationService notifications,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var query = db.Follows.AsTracking();
            if (request.OnlyUserId is not null)
            {
                query = query.Where(f => f.UserId == request.OnlyUserId.Value);
            }

            var follows = await query.ToListAsync(cancellationToken);
            if (follows.Count == 0)
            {
                return new Response(0, 0);
            }

            var catConfig = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var users = await db.Users.AsNoTracking().ToDictionaryAsync(static u => u.Id, cancellationToken);
            var existingRefs = (await db.Requests.AsNoTracking().Select(static r => r.BookRef).ToListAsync(cancellationToken))
                .Select(static r => r.Value)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var now = clock.GetUtcNow();
            var createdCount = 0;

            foreach (var follow in follows)
            {
                createdCount += await CheckSingleFollowAsync(follow, catConfig, users, existingRefs, now, cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(follows.Count, createdCount);
        }

        private async Task<int> CheckSingleFollowAsync(
            Follow follow,
            CatalogRuntimeConfig catConfig,
            Dictionary<UserId, User> users,
            HashSet<string> existingRefs,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var booksRes = await catalog.ListByAsync(catConfig, follow.Kind, follow.TargetName, 50, cancellationToken);
            if (booksRes.IsError)
            {
                return 0;
            }

            var seen = follow.GetSeenRefs();
            var created = 0;
            var user = users.GetValueOrDefault(follow.UserId);

            foreach (var book in booksRes.Value)
            {
                if (seen.Contains(book.Ref.Value)
                    || !follow.AutoRequest
                    || user is null
                    || user.IsDisabled
                    || !user.EffectiveCanRequest
                    || !existingRefs.Add(book.Ref.Value))
                {
                    continue;
                }

                if (await CreateFollowedRequestAsync(follow, user, book, now, cancellationToken))
                {
                    created++;
                }
            }

            follow.RecordChecked(booksRes.Value.Select(static b => b.Ref.Value), now);
            return created;
        }

        private async Task<bool> CreateFollowedRequestAsync(
            Follow follow,
            User user,
            CatalogBook book,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var author = book.Authors.Count > 0 ? book.Authors[0] : follow.TargetName;
            var reqRes = BookRequest.Create(
                book.Ref,
                book.Title,
                author,
                user.PreferredFormat,
                user.Id,
                user.EffectiveAutoApprove,
                now,
                book.Isbn13,
                book.CoverSmallUrl?.AbsoluteUri ?? book.CoverUrl?.AbsoluteUri);

            if (reqRes.IsError)
            {
                return false;
            }

            var entity = reqRes.Value;
            db.Requests.Add(entity);
            if (entity.Status == RequestStatus.Searching)
            {
                await RequestConfigLoader.DispatchIfConfiguredAsync(
                    entity,
                    db,
                    secrets,
                    chaptarr,
                    indexers,
                    downloadClients,
                    clock,
                    cancellationToken);
            }

            await RequestConfigLoader.NotifyBestEffortAsync(
                db,
                secrets,
                notifications,
                clock,
                new NotificationEvent("requested", $"New followed eBook: {entity.Title}", $"Auto-requested for {user.Username} ({follow.Kind}: {follow.TargetName}).", null),
                cancellationToken);
            return true;
        }
    }
}
