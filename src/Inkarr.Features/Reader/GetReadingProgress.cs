using ErrorOr;
using Inkarr.Domain.Reader;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Reader;

public static class GetReadingProgress
{
    public sealed record Request(UserId ActorId, string BookKey);

    public sealed record Response(ReadingProgressDto Progress);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var cleanKey = ReadingProgress.NormalizeBookKey(request.BookKey);
            if (cleanKey is null)
            {
                return Error.Validation("reader.invalid_book_key", "A valid book key is required.");
            }

            var entity = await db.ReadingProgress
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    p => p.UserId == request.ActorId && p.BookKey == cleanKey,
                    cancellationToken);

            if (entity is null)
            {
                return Error.NotFound("reader.progress_not_found", "No saved reading progress for this book.");
            }

            return new Response(ReadingProgressDto.From(entity));
        }
    }
}
