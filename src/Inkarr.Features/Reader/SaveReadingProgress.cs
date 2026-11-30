using ErrorOr;
using Inkarr.Domain.Reader;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Reader;

public static class SaveReadingProgress
{
    private const int MaxEntriesPerUser = 250;

    public sealed record Request(
        UserId ActorId,
        string BookKey,
        string BookRef,
        string Title,
        string PrimaryAuthor,
        string? CoverImage,
        string Cfi,
        double Fraction,
        string? ChapterLabel);

    public sealed record Response(ReadingProgressDto Progress);

    public sealed class Handler(
        InkarrDbContext db,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var cleanKey = ReadingProgress.NormalizeBookKey(request.BookKey);
            var cleanRef = ReadingProgress.NormalizeBookKey(request.BookRef);
            if (cleanKey is null || !string.Equals(cleanKey, cleanRef, StringComparison.Ordinal))
            {
                return Error.Validation("reader.invalid_book_key", "Book key must match the book reference.");
            }

            var now = clock.GetUtcNow();
            var existing = await db.ReadingProgress
                .AsTracking()
                .FirstOrDefaultAsync(
                    p => p.UserId == request.ActorId && p.BookKey == cleanKey,
                    cancellationToken);

            if (existing is not null)
            {
                return await UpdateExistingAsync(existing, request, now, cancellationToken);
            }

            return await InsertOrRetryUpdateAsync(cleanKey, request, now, cancellationToken);
        }

        private async Task<ErrorOr<Response>> UpdateExistingAsync(
            ReadingProgress existing,
            Request request,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var updated = existing.Update(
                request.BookRef,
                request.Title,
                request.PrimaryAuthor,
                request.CoverImage,
                request.Cfi,
                request.Fraction,
                request.ChapterLabel,
                now);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(ReadingProgressDto.From(existing));
        }

        private async Task<ErrorOr<Response>> InsertOrRetryUpdateAsync(
            string cleanKey,
            Request request,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var created = ReadingProgress.Create(
                request.ActorId,
                cleanKey,
                request.BookRef,
                request.Title,
                request.PrimaryAuthor,
                request.CoverImage,
                request.Cfi,
                request.Fraction,
                request.ChapterLabel,
                now);
            if (created.IsError)
            {
                return created.Errors;
            }

            await PruneOldestIfAtCapAsync(request.ActorId, cancellationToken);
            db.ReadingProgress.Add(created.Value);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return new Response(ReadingProgressDto.From(created.Value));
            }
            catch (DbUpdateException)
            {
                db.Entry(created.Value).State = EntityState.Detached;
                var raced = await db.ReadingProgress
                    .AsTracking()
                    .FirstOrDefaultAsync(
                        p => p.UserId == request.ActorId && p.BookKey == cleanKey,
                        cancellationToken);
                if (raced is null)
                {
                    throw;
                }

                return await UpdateExistingAsync(raced, request, now, cancellationToken);
            }
        }

        private async Task PruneOldestIfAtCapAsync(UserId userId, CancellationToken cancellationToken)
        {
            var existing = await db.ReadingProgress
                .AsTracking()
                .Where(p => p.UserId == userId)
                .ToListAsync(cancellationToken);

            if (existing.Count < MaxEntriesPerUser)
            {
                return;
            }

            var toRemove = existing
                .OrderBy(static p => p.UpdatedAt)
                .Take(existing.Count - MaxEntriesPerUser + 1);
            db.ReadingProgress.RemoveRange(toRemove);
        }
    }
}
