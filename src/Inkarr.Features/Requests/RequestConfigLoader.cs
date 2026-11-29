using System.Globalization;
using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Scoring;
using Inkarr.Domain.Settings;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Indexers;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Notifications;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

internal static class RequestConfigLoader
{
    public static readonly string[] OrderedClientKinds =
        ["sabnzbd", "qbittorrent", "nzbget", "transmission", "deluge"];

    public static async Task<ChaptarrRuntimeConfig> LoadChaptarrAsync(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var settings = await db.ChaptarrSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(static c => c.Id == ChaptarrSettings.SingletonId, cancellationToken)
            ?? ChaptarrSettings.CreateDefault(clock.GetUtcNow());

        var apiKey = string.IsNullOrEmpty(settings.ApiKeyProtected)
            ? string.Empty
            : secrets.Unprotect(settings.ApiKeyProtected);

        return new ChaptarrRuntimeConfig(apiKey, settings);
    }

    public static async Task<LibraryRuntimeConfig> LoadLibraryAsync(
        InkarrDbContext db,
        ISecretProtector secrets,
        LibraryPathOptions pathOptions,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var settings = await db.LibrarySettings
            .AsNoTracking()
            .FirstOrDefaultAsync(static l => l.Id == LibrarySettings.SingletonId, cancellationToken)
            ?? LibrarySettings.CreateDefault(clock.GetUtcNow());

        var apiKey = string.IsNullOrEmpty(settings.ApiKeyProtected)
            ? string.Empty
            : secrets.Unprotect(settings.ApiKeyProtected);

        return new LibraryRuntimeConfig(apiKey, pathOptions.LibraryDirectory, settings);
    }

    public static async Task<IndexerRuntimeConfig> LoadIndexersAsync(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var settings = await db.IndexerSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(static i => i.Id == IndexerSettings.SingletonId, cancellationToken)
            ?? IndexerSettings.CreateDefault(clock.GetUtcNow());

        var prowlarrKey = string.IsNullOrEmpty(settings.ProwlarrApiKeyProtected)
            ? string.Empty
            : secrets.Unprotect(settings.ProwlarrApiKeyProtected);
        var newznabKey = string.IsNullOrEmpty(settings.NewznabApiKeyProtected)
            ? string.Empty
            : secrets.Unprotect(settings.NewznabApiKeyProtected);

        return new IndexerRuntimeConfig(settings, prowlarrKey, newznabKey);
    }

    public static async Task<IReadOnlyList<DownloadClientRuntimeConfig>> LoadDownloadClientsAsync(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var saved = await db.DownloadClientSettings.AsNoTracking().ToListAsync(cancellationToken);
        var byKind = saved.ToDictionary(static s => s.ClientKind, StringComparer.OrdinalIgnoreCase);
        var now = clock.GetUtcNow();
        var list = new List<DownloadClientRuntimeConfig>(OrderedClientKinds.Length);

        for (var i = 0; i < OrderedClientKinds.Length; i++)
        {
            var kind = OrderedClientKinds[i];
            var settings = byKind.TryGetValue(kind, out var existing)
                ? existing
                : DownloadClientSettings.CreateDefault(kind, i + 1, now).Value;
            var secret = string.IsNullOrEmpty(settings.SecretProtected)
                ? string.Empty
                : secrets.Unprotect(settings.SecretProtected);
            list.Add(new DownloadClientRuntimeConfig(settings, secret));
        }

        return list;
    }

    public static async Task DispatchIfConfiguredAsync(
        BookRequest req,
        InkarrDbContext db,
        ISecretProtector secrets,
        IChaptarrClient chaptarr,
        IIndexerService indexers,
        IDownloadClientRouter downloadClients,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var cfg = await LoadChaptarrAsync(db, secrets, clock, cancellationToken);
        if (cfg.Settings.Enabled && !string.IsNullOrEmpty(cfg.Settings.ServerAddress) && !string.IsNullOrEmpty(cfg.ApiKey))
        {
            await DispatchChaptarrAsync(req, cfg, chaptarr, clock, cancellationToken);
            return;
        }

        await DispatchDirectAsync(req, db, secrets, indexers, downloadClients, clock, cancellationToken);
    }

    private static async Task DispatchChaptarrAsync(
        BookRequest req,
        ChaptarrRuntimeConfig cfg,
        IChaptarrClient chaptarr,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (string.Equals(req.AcquisitionClient, "chaptarr", StringComparison.Ordinal)
            && int.TryParse(req.AcquisitionRef, NumberStyles.None, CultureInfo.InvariantCulture, out var existingId))
        {
            var retry = await chaptarr.TriggerSearchAsync(cfg, existingId, cancellationToken);
            if (retry.IsError)
            {
                req.MarkFailed(retry.FirstError.Code, now);
            }
            else
            {
                req.MarkHandedToClient("chaptarr", existingId.ToString(CultureInfo.InvariantCulture), now, "chaptarr_waiting");
            }

            return;
        }

        var sent = await chaptarr.SendBookAsync(cfg, req.BookRef, req.Title, req.PrimaryAuthor, req.Isbn13, cancellationToken);
        if (sent.IsError)
        {
            if (sent.FirstError.Type == ErrorType.NotFound)
            {
                req.MarkNotFound(sent.FirstError.Code, now);
            }
            else
            {
                req.MarkFailed(sent.FirstError.Code, now);
            }

            return;
        }

        req.MarkHandedToClient(
            "chaptarr",
            sent.Value.ChaptarrBookId.ToString(CultureInfo.InvariantCulture),
            now,
            "chaptarr_waiting");
    }

    private static async Task DispatchDirectAsync(
        BookRequest req,
        InkarrDbContext db,
        ISecretProtector secrets,
        IIndexerService indexers,
        IDownloadClientRouter downloadClients,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var idxCfg = await LoadIndexersAsync(db, secrets, clock, cancellationToken);
        if (!idxCfg.Settings.AutoPickEnabled || (!idxCfg.Settings.ProwlarrEnabled && !idxCfg.Settings.NewznabEnabled))
        {
            return;
        }

        var clients = await LoadDownloadClientsAsync(db, secrets, clock, cancellationToken);
        var enabledProtocols = clients
            .Where(static c => c.Settings.Enabled && !string.IsNullOrEmpty(c.Settings.ServerAddress))
            .Select(static c => c.Settings.Protocol)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (enabledProtocols.Count == 0)
        {
            return;
        }

        var query = string.IsNullOrWhiteSpace(req.PrimaryAuthor) ? req.Title : $"{req.Title} {req.PrimaryAuthor}";
        var target = new ReleaseTarget(req.Title, [req.PrimaryAuthor], "english", req.PreferredFormat, idxCfg.Settings.RequireAuthor);
        var found = await indexers.SearchAsync(idxCfg, query, target, cancellationToken);
        var now = clock.GetUtcNow();
        if (found.IsError)
        {
            req.MarkFailed(found.FirstError.Code, now);
            return;
        }

        var best = found.Value.FirstOrDefault(r => r.AutoPickAllowed && enabledProtocols.Contains(r.Protocol));
        if (best is null)
        {
            req.MarkNotFound("no_auto_pick_release", now);
            return;
        }

        var sub = await downloadClients.SubmitAsync(clients, best.Protocol, best.DownloadUri, best.Title, cancellationToken);
        if (sub.IsError)
        {
            req.MarkFailed(sub.FirstError.Code, now);
            return;
        }

        req.MarkHandedToClient(sub.Value.ClientKind, sub.Value.ExternalRef, now);
    }

    public static async Task NotifyBestEffortAsync(
        InkarrDbContext db,
        ISecretProtector secrets,
        INotificationService notifications,
        TimeProvider clock,
        NotificationEvent ev,
        CancellationToken cancellationToken)
    {
        var settings = await db.NotificationSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(static n => n.Id == NotificationSettings.SingletonId, cancellationToken)
            ?? NotificationSettings.CreateDefault(clock.GetUtcNow());

        if (!settings.DiscordEnabled && !settings.NtfyEnabled)
        {
            return;
        }

        var webhook = string.IsNullOrEmpty(settings.DiscordWebhookProtected)
            ? string.Empty
            : secrets.Unprotect(settings.DiscordWebhookProtected);
        var ntfyToken = string.IsNullOrEmpty(settings.NtfyTokenProtected)
            ? string.Empty
            : secrets.Unprotect(settings.NtfyTokenProtected);

        await notifications.NotifyAsync(new NotificationRuntimeConfig(settings, webhook, ntfyToken), ev, cancellationToken);
    }
}
