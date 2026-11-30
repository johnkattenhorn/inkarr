using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Companion;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Catalog;

public static class RequestBookAudiobook
{
    public sealed record Request(UserSummary Actor, BookRef BookRef, string Asin);

    public sealed record Response(
        string RequestId,
        string Asin,
        string Status,
        string? SpokarrLink);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        ISpokarrCompanionClient spokarr,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var settings = await db.SpokarrSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static s => s.Id == SpokarrSettings.SingletonId, cancellationToken);

            if (settings is null || !settings.Enabled)
            {
                return Error.Validation("spokarr.disabled", "Spokarr companion integration is not enabled.");
            }

            var allowed = (settings.AllowMemberRequests && request.Actor.CanRequest) || request.Actor.ManageRequests;
            if (!allowed)
            {
                return Error.Forbidden("spokarr.forbidden", "You do not have permission to request audiobooks.");
            }

            var password = string.IsNullOrEmpty(settings.PasswordProtected)
                ? string.Empty
                : secrets.Unprotect(settings.PasswordProtected) ?? string.Empty;
            var publicBase = settings.EffectivePublicAddress();
            var runtimeConfig = new SpokarrRuntimeConfig(settings.ServerAddress, publicBase, settings.Username, password);

            string? title = null;
            string? primaryAuthor = null;
            var catalogConfig = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var bookResult = await catalog.GetBookAsync(catalogConfig, request.BookRef, cancellationToken);
            if (!bookResult.IsError)
            {
                title = bookResult.Value.Title;
                primaryAuthor = bookResult.Value.Authors.Count > 0 ? bookResult.Value.Authors[0] : string.Empty;
            }

            var created = await spokarr.RequestAudiobookAsync(runtimeConfig, request.Asin, title, primaryAuthor, cancellationToken);
            if (created.IsError)
            {
                return created.Errors;
            }

            var spokarrUrl = string.IsNullOrEmpty(publicBase)
                ? null
                : $"{publicBase}/#/book/{Uri.EscapeDataString(created.Value.Asin)}";

            return new Response(created.Value.RequestId, created.Value.Asin, created.Value.Status, spokarrUrl);
        }
    }
}
