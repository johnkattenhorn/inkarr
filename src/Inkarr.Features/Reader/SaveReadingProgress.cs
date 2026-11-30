using ErrorOr;
using Inkarr.Domain.Reader;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Reader;

public static class SaveReadingProgress
{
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
            if (cleanKey is null)
            {
                return Error.Validation("reader.invalid_book_key", "A valid book key is required.");
            }

            var now = clock.GetUtcNow();
            var existing = await db.ReadingProgress
                .AsTracking()
                .FirstOrDefaultAsync(
                    p => p.UserId == request.ActorId && p.BookKey == cleanKey,
                    cancellationToken);

            if (existing is null)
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

                db.ReadingProgress.Add(created.Value);
                await db.SaveChangesAsync(cancellationToken);
                return new Response(ReadingProgressDto.From(created.Value));
            }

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
    }
}
