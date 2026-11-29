using ErrorOr;
using Inkarr.Domain.ReadingLists;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.ReadingLists;

public static class ImportGoodreadsCsv
{
    public sealed record Request(
        UserSummary Actor,
        string CsvContent,
        bool ToReadOnly);

    public sealed record Response(int ImportedCount, int UpdatedCount);

    public sealed class Handler(InkarrDbContext db, TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var parsed = GoodreadsCsvParser.Parse(request.CsvContent, request.ToReadOnly);
            if (parsed.IsError)
            {
                return parsed.Errors;
            }

            var existing = await db.ReadingListEntries
                .AsTracking()
                .Where(e => e.UserId == request.Actor.Id && e.Source == "Goodreads")
                .ToDictionaryAsync(static e => e.ExternalId, StringComparer.OrdinalIgnoreCase, cancellationToken);

            var now = clock.GetUtcNow();
            var imported = 0;
            var updated = 0;

            foreach (var row in parsed.Value)
            {
                if (existing.TryGetValue(row.ExternalId, out var current))
                {
                    current.UpdateSync(row.Title, row.Author, row.Isbn13, null, now);
                    updated++;
                    continue;
                }

                var created = ReadingListEntry.Create(
                    request.Actor.Id,
                    "Goodreads",
                    row.ExternalId,
                    row.Title,
                    row.Author,
                    row.Isbn13,
                    null,
                    now);
                if (created.IsError)
                {
                    continue;
                }

                db.ReadingListEntries.Add(created.Value);
                existing[row.ExternalId] = created.Value;
                imported++;
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(imported, updated);
        }
    }
}
