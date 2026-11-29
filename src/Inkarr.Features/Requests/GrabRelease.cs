using ErrorOr;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Infrastructure.Downloads;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class GrabRelease
{
    public sealed record Request(
        RequestId Id,
        UserSummary Actor,
        string Protocol,
        string DownloadAddress,
        string ReleaseTitle);

    public sealed record Response(RequestDto Request);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IDownloadClientRouter downloadClients,
        LibraryPathOptions libraryPath,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (!Uri.TryCreate(request.DownloadAddress.Trim(), UriKind.Absolute, out var uri)
                || (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(uri.Scheme, "magnet", StringComparison.OrdinalIgnoreCase)))
            {
                return Error.Validation("release.invalid_uri", "Release download URL must be HTTP(S) or magnet.");
            }

            var entity = await db.Requests
                .AsTracking()
                .FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
            if (entity is null)
            {
                return Error.NotFound("request.not_found", "Request not found.");
            }

            var clients = await RequestConfigLoader.LoadDownloadClientsAsync(db, secrets, clock, cancellationToken);
            var submission = await downloadClients.SubmitAsync(clients, request.Protocol, uri, request.ReleaseTitle, cancellationToken);
            if (submission.IsError)
            {
                return submission.Errors;
            }

            var now = clock.GetUtcNow();
            if (entity.Status == RequestStatus.Pending)
            {
                _ = entity.Approve(request.Actor.Id, now);
            }

            entity.MarkHandedToClient(submission.Value.ClientKind, submission.Value.ExternalRef, now);
            await db.SaveChangesAsync(cancellationToken);

            var requesterName = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == entity.RequestedBy)
                .Select(static u => u.Username)
                .FirstOrDefaultAsync(cancellationToken) ?? "Unknown";

            return new Response(RequestDto.From(entity, requesterName, request.Actor.Username, libraryPath.LibraryDirectory));
        }
    }
}
