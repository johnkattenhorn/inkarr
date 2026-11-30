using System.Globalization;
using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Delivery;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Email;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Inkarr.Features.Requests;

public static class PollActiveRequests
{
    private static readonly TimeSpan StallThreshold = TimeSpan.FromMinutes(30);

    public sealed record Request;

    public sealed record Response(int CheckedCount, int CompletedCount);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IChaptarrClient chaptarr,
        IIndexerService indexers,
        IDownloadClientRouter downloadClients,
        ILibraryService library,
        LibraryPathOptions libraryPath,
        TimeProvider clock,
        IEbookEmailSender? emailSender = null,
        ILogger<Handler>? logger = null) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            await ProcessAutomaticRetriesAsync(now, cancellationToken);

            var active = await db.Requests
                .AsTracking()
                .Where(static r => r.Status == RequestStatus.Downloading && r.AcquisitionClient != null && r.AcquisitionRef != null)
                .ToListAsync(cancellationToken);

            if (active.Count == 0)
            {
                await db.SaveChangesAsync(cancellationToken);
                return new Response(0, 0);
            }

            var chaptarrCfg = await RequestConfigLoader.LoadChaptarrAsync(db, secrets, clock, cancellationToken);
            var clients = await RequestConfigLoader.LoadDownloadClientsAsync(db, secrets, clock, cancellationToken);
            var libCfg = await RequestConfigLoader.LoadLibraryAsync(db, secrets, libraryPath, clock, cancellationToken);
            List<BookRequest> completedItems = [];

            foreach (var item in active)
            {
                var didComplete = string.Equals(item.AcquisitionClient, "chaptarr", StringComparison.Ordinal)
                    ? await PollChaptarrItemAsync(item, chaptarrCfg, libCfg, now, cancellationToken)
                    : await PollDirectClientItemAsync(item, clients, libCfg, now, cancellationToken);
                if (didComplete)
                {
                    completedItems.Add(item);
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            if (emailSender is not null)
            {
                foreach (var item in completedItems)
                {
                    await AutoSendToKindleHelper.TryAutoSendAsync(
                        db,
                        secrets,
                        emailSender,
                        libraryPath.LibraryDirectory,
                        item,
                        logger,
                        cancellationToken);
                }
            }

            return new Response(active.Count, completedItems.Count);
        }

        private async Task ProcessAutomaticRetriesAsync(DateTimeOffset now, CancellationToken cancellationToken)
        {
            var candidates = await db.Requests
                .AsTracking()
                .Where(static r => (r.Status == RequestStatus.NotFound || r.Status == RequestStatus.Failed)
                    && r.NextRetryAt != null)
                .ToListAsync(cancellationToken);

            foreach (var item in candidates.Where(r => r.NextRetryAt <= now))
            {
                item.BeginAutomaticRetry(now);
                await RequestConfigLoader.DispatchIfConfiguredAsync(
                    item,
                    db,
                    secrets,
                    chaptarr,
                    indexers,
                    downloadClients,
                    clock,
                    cancellationToken);
            }
        }

        private async Task<bool> PollChaptarrItemAsync(
            BookRequest item,
            ChaptarrRuntimeConfig chaptarrCfg,
            LibraryRuntimeConfig libCfg,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            if (!chaptarrCfg.Settings.Enabled
                || string.IsNullOrEmpty(chaptarrCfg.ApiKey)
                || !int.TryParse(item.AcquisitionRef, NumberStyles.None, CultureInfo.InvariantCulture, out var bookId))
            {
                return false;
            }

            var status = await chaptarr.GetStatusAsync(chaptarrCfg, bookId, cancellationToken);
            if (status.IsError)
            {
                return false;
            }

            if (string.Equals(status.Value.State, "done", StringComparison.Ordinal))
            {
                await MarkAvailableAndScanAsync(item, libCfg, status.Value.ImportedPath, now, cancellationToken);
                return true;
            }

            var lastProgress = item.LastProgressAt ?? item.UpdatedAt;
            var stalled = now - lastProgress >= StallThreshold && status.Value.Progress <= item.Progress;
            item.UpdateDownloadProgress(status.Value.Progress, status.Value.Eta, status.Value.Message, stalled, now);
            return false;
        }

        private async Task<bool> PollDirectClientItemAsync(
            BookRequest item,
            IReadOnlyList<DownloadClientRuntimeConfig> clients,
            LibraryRuntimeConfig libCfg,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(item.AcquisitionClient) || string.IsNullOrEmpty(item.AcquisitionRef))
            {
                return false;
            }

            var status = await downloadClients.GetStatusAsync(clients, item.AcquisitionClient, item.AcquisitionRef, cancellationToken);
            if (status.IsError)
            {
                return false;
            }

            if (string.Equals(status.Value.State, "failed", StringComparison.Ordinal))
            {
                item.MarkFailed(status.Value.MessageCode ?? "download_failed", now);
                return false;
            }

            if (string.Equals(status.Value.State, "done", StringComparison.Ordinal))
            {
                var imported = string.IsNullOrWhiteSpace(status.Value.CompletedPath)
                    ? Error.NotFound("import.missing_path", "Download client did not return a file path.")
                    : SafeEbookImporter.Import(
                        status.Value.CompletedPath,
                        libraryPath.LibraryDirectory,
                        item.PrimaryAuthor,
                        item.Title,
                        item.PreferredFormat);

                if (imported.IsError)
                {
                    item.MarkFailed(imported.FirstError.Code, now);
                    return false;
                }

                await MarkAvailableAndScanAsync(item, libCfg, imported.Value, now, cancellationToken);
                return true;
            }

            var isStalled = string.Equals(status.Value.State, "stalled", StringComparison.Ordinal)
                || (now - (item.LastProgressAt ?? item.UpdatedAt) >= StallThreshold && status.Value.Progress <= item.Progress);
            item.UpdateDownloadProgress(status.Value.Progress, status.Value.Eta, status.Value.MessageCode, isStalled, now);
            return false;
        }

        private async Task MarkAvailableAndScanAsync(
            BookRequest item,
            LibraryRuntimeConfig libCfg,
            string? importedPath,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            await library.TriggerScanAsync(libCfg, cancellationToken);
            var libItems = await library.GetItemsAsync(libCfg, cancellationToken);
            var match = library.FindMatch(libItems, item.Title, [item.PrimaryAuthor], item.Isbn13);
            item.MarkAvailable(match?.Id, match?.ReadLink, importedPath ?? match?.FilePath, now);
        }
    }
}
