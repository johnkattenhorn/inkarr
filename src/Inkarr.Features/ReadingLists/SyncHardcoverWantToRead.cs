using ErrorOr;
using Inkarr.Domain.ReadingLists;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Features.Catalog;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.ReadingLists;

public static class SyncHardcoverWantToRead
{
    public sealed record Request(UserSummary Actor, string? PersonalTokenOverride);

    public sealed record Response(int ImportedCount, int UpdatedCount);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var catCfg = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var token = !string.IsNullOrWhiteSpace(request.PersonalTokenOverride)
                ? request.PersonalTokenOverride.Trim()
                : catCfg.HardcoverToken;

            if (string.IsNullOrEmpty(token))
            {
                return Error.Validation("hardcover.token_required", "Configure a Hardcover API token in Settings or provide your personal token to sync Want-to-Read.");
            }

            var wtr = await catalog.GetHardcoverWantToReadAsync(token, 150, cancellationToken);
            if (wtr.IsError)
            {
                return wtr.Errors;
            }

            var existing = await db.ReadingListEntries
                .AsTracking()
                .Where(e => e.UserId == request.Actor.Id && e.Source == "Hardcover")
                .ToDictionaryAsync(static e => e.ExternalId, StringComparer.OrdinalIgnoreCase, cancellationToken);

            var now = clock.GetUtcNow();
            var imported = 0;
            var updated = 0;

            foreach (var book in wtr.Value)
            {
                var extId = book.Ref.Value;
                var author = book.Authors.Count > 0 ? book.Authors[0] : string.Empty;
                if (existing.TryGetValue(extId, out var current))
                {
                    current.UpdateSync(book.Title, author, book.Isbn13, book.Ref, now);
                    updated++;
                    continue;
                }

                var created = ReadingListEntry.Create(
                    request.Actor.Id,
                    "Hardcover",
                    extId,
                    book.Title,
                    author,
                    book.Isbn13,
                    book.Ref,
                    now);
                if (created.IsError)
                {
                    continue;
                }

                db.ReadingListEntries.Add(created.Value);
                existing[extId] = created.Value;
                imported++;
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(imported, updated);
        }
    }
}
