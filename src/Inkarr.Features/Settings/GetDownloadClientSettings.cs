using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Requests;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetDownloadClientSettings
{
    public sealed record Request;

    public sealed record Response(IReadOnlyList<DownloadClientDto> Clients);

    public sealed class Handler(InkarrDbContext db, TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var saved = await db.DownloadClientSettings.AsNoTracking().ToListAsync(cancellationToken);
            var byKind = saved.ToDictionary(static s => s.ClientKind, StringComparer.OrdinalIgnoreCase);
            var now = clock.GetUtcNow();
            var list = new List<DownloadClientDto>(RequestConfigLoader.OrderedClientKinds.Length);

            for (var i = 0; i < RequestConfigLoader.OrderedClientKinds.Length; i++)
            {
                var kind = RequestConfigLoader.OrderedClientKinds[i];
                var entity = byKind.TryGetValue(kind, out var existing)
                    ? existing
                    : DownloadClientSettings.CreateDefault(kind, i + 1, now).Value;
                list.Add(DownloadClientDto.From(entity));
            }

            return new Response(list);
        }
    }
}
