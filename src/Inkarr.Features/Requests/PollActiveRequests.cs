using System.Globalization;
using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class PollActiveRequests
{
    private static readonly TimeSpan StallThreshold = TimeSpan.FromHours(6);

    public sealed record Request;

    public sealed record Response(int CheckedCount, int CompletedCount);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IChaptarrClient chaptarr,
        ILibraryService library,
        LibraryPathOptions libraryPath,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var active = await db.Requests
                .AsTracking()
                .Where(static r => r.Status == RequestStatus.Downloading && r.AcquisitionClient == "chaptarr" && r.AcquisitionRef != null)
                .ToListAsync(cancellationToken);

            if (active.Count == 0)
            {
                return new Response(0, 0);
            }

            var chaptarrCfg = await RequestConfigLoader.LoadChaptarrAsync(db, secrets, clock, cancellationToken);
            if (!chaptarrCfg.Settings.Enabled || string.IsNullOrEmpty(chaptarrCfg.ApiKey))
            {
                return new Response(0, 0);
            }

            var libCfg = await RequestConfigLoader.LoadLibraryAsync(db, secrets, libraryPath, clock, cancellationToken);
            var completed = 0;
            var now = clock.GetUtcNow();

            foreach (var item in active)
            {
                if (!int.TryParse(item.AcquisitionRef, NumberStyles.None, CultureInfo.InvariantCulture, out var bookId))
                {
                    continue;
                }

                var status = await chaptarr.GetStatusAsync(chaptarrCfg, bookId, cancellationToken);
                if (status.IsError)
                {
                    continue;
                }

                if (string.Equals(status.Value.State, "done", StringComparison.Ordinal))
                {
                    await library.TriggerScanAsync(libCfg, cancellationToken);
                    var libItems = await library.GetItemsAsync(libCfg, cancellationToken);
                    var match = library.FindMatch(libItems, item.Title, [item.PrimaryAuthor], item.Isbn13);
                    item.MarkAvailable(match?.Id, match?.ReadLink, status.Value.ImportedPath ?? match?.FilePath, now);
                    completed++;
                }
                else
                {
                    var lastProgress = item.LastProgressAt ?? item.UpdatedAt;
                    var stalled = now - lastProgress > StallThreshold && status.Value.Progress <= item.Progress;
                    item.UpdateDownloadProgress(status.Value.Progress, status.Value.Eta, status.Value.Message, stalled, now);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(active.Count, completed);
        }
    }
}
