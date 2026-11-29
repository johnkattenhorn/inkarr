using System.Globalization;
using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Infrastructure.Acquisition;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

internal static class RequestConfigLoader
{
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

    public static async Task DispatchIfConfiguredAsync(
        BookRequest req,
        InkarrDbContext db,
        ISecretProtector secrets,
        IChaptarrClient chaptarr,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var cfg = await LoadChaptarrAsync(db, secrets, clock, cancellationToken);
        if (!cfg.Settings.Enabled || string.IsNullOrEmpty(cfg.Settings.ServerAddress) || string.IsNullOrEmpty(cfg.ApiKey))
        {
            return;
        }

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
}
