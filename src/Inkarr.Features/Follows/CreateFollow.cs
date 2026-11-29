using ErrorOr;
using Inkarr.Domain.Follows;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Features.Catalog;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Follows;

public static class CreateFollow
{
    public sealed record Request(
        UserSummary Actor,
        string Kind,
        string TargetName,
        bool AutoRequest);

    public sealed record Response(FollowDto Follow);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var created = Follow.Create(request.Actor.Id, request.Kind, request.TargetName, request.AutoRequest, now);
            if (created.IsError)
            {
                return created.Errors;
            }

            var entity = created.Value;
            var exists = await db.Follows
                .AsNoTracking()
                .AnyAsync(f => f.UserId == request.Actor.Id && f.TargetKey == entity.TargetKey, cancellationToken);
            if (exists)
            {
                return Error.Conflict("follow.duplicate", "You are already following this author or series.");
            }

            // Seed currently known books so only truly new releases auto-request later.
            var catConfig = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var existingBooks = await catalog.ListByAsync(catConfig, entity.Kind, entity.TargetName, 50, cancellationToken);
            if (!existingBooks.IsError)
            {
                entity.RecordChecked(existingBooks.Value.Select(static b => b.Ref.Value), now);
            }

            db.Follows.Add(entity);
            await db.SaveChangesAsync(cancellationToken);
            return new Response(FollowDto.From(entity));
        }
    }
}
