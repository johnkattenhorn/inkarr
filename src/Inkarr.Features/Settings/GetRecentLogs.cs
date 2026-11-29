using ErrorOr;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Observability;

namespace Inkarr.Features.Settings;

public static class GetRecentLogs
{
    public sealed record Request(string? Level, int Limit = 200);

    public sealed record Response(IReadOnlyList<LogEntryDto> Entries);

    public sealed class Handler(InMemoryLogRingBuffer buffer) : IHandler<Request, Response>
    {
        public Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var entries = buffer.GetRecent(request.Level, request.Limit);
            return Task.FromResult<ErrorOr<Response>>(new Response(entries));
        }
    }
}
