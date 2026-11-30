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

public static class GetBookAudiobookStatus
{
    public sealed record Request(UserSummary Actor, BookRef BookRef);

    public sealed record AudiobookMatchDto(
        string Asin,
        string Title,
        IReadOnlyList<string> Authors,
        IReadOnlyList<string> Narrators,
        int RuntimeMinutes,
        bool Abridged,
        string? CoverImage,
        double? Progress,
        string? SpokarrLink,
        string? ListenLink);

    public sealed record Response(
        bool Enabled,
        string State,
        bool CanRequest,
        AudiobookMatchDto? Match,
        string? SearchLink,
        string? ErrorMessage);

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
                return new Response(false, "disabled", false, null, null, null);
            }

            var catalogConfig = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var bookResult = await catalog.GetBookAsync(catalogConfig, request.BookRef, cancellationToken);
            if (bookResult.IsError)
            {
                return bookResult.Errors;
            }

            var book = bookResult.Value;
            var primaryAuthor = book.Authors.Count > 0 ? book.Authors[0] : string.Empty;
            var publicBase = settings.EffectivePublicAddress();
            var searchUrl = BuildSearchUrl(publicBase, book.Title, primaryAuthor);
            var canRequest = (settings.AllowMemberRequests && request.Actor.CanRequest) || request.Actor.ManageRequests;

            var password = string.IsNullOrEmpty(settings.PasswordProtected)
                ? string.Empty
                : secrets.Unprotect(settings.PasswordProtected) ?? string.Empty;
            var runtimeConfig = new SpokarrRuntimeConfig(settings.ServerAddress, publicBase, settings.Username, password);

            var lookup = await spokarr.LookupAsync(runtimeConfig, book.Title, primaryAuthor, cancellationToken);
            if (lookup.IsError)
            {
                return new Response(true, "unavailable", false, null, searchUrl, lookup.FirstError.Description);
            }

            var candidate = lookup.Value;
            if (candidate is null)
            {
                return new Response(true, "not_found", false, null, searchUrl, null);
            }

            var listenUrl = await BuildListenUrlAsync(db, candidate.AbsItemId, cancellationToken);
            var spokarrBookUrl = string.IsNullOrEmpty(publicBase) ? null : $"{publicBase}/#/book/{Uri.EscapeDataString(candidate.Asin)}";
            var state = MapState(candidate.StatusState);
            var dto = new AudiobookMatchDto(
                candidate.Asin,
                candidate.Title,
                candidate.Authors,
                candidate.Narrators,
                candidate.RuntimeMinutes,
                candidate.Abridged,
                candidate.CoverImage,
                candidate.Progress,
                spokarrBookUrl,
                listenUrl);

            return new Response(true, state, canRequest && string.Equals(state, "requestable", StringComparison.Ordinal), dto, searchUrl, null);
        }

        private static async Task<string?> BuildListenUrlAsync(
            InkarrDbContext db,
            string? absItemId,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(absItemId))
            {
                return null;
            }

            var lib = await db.LibrarySettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static l => l.Id == LibrarySettings.SingletonId, cancellationToken);

            if (lib is null
                || !string.Equals(lib.Provider, "Audiobookshelf", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(lib.PublicAddress))
            {
                return null;
            }

            return $"{lib.PublicAddress.TrimEnd('/')}/item/{Uri.EscapeDataString(absItemId)}";
        }

        private static string? BuildSearchUrl(string publicBase, string title, string author)
        {
            if (string.IsNullOrEmpty(publicBase))
            {
                return null;
            }

            var q = string.IsNullOrWhiteSpace(author) ? title.Trim() : $"{title.Trim()} {author.Trim()}";
            return $"{publicBase}/#/search?q={Uri.EscapeDataString(q)}";
        }

        private static string MapState(string? statusState) =>
            statusState?.ToUpperInvariant() switch
            {
                "AVAILABLE" => "available",
                "DOWNLOADING" or "IMPORTING" => "downloading",
                "PENDING" or "APPROVED" or "REQUESTED" => "requested",
                _ => "requestable",
            };
    }
}
