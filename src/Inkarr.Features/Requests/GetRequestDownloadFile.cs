using ErrorOr;
using Inkarr.Domain.Files;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Requests;

public static class GetRequestDownloadFile
{
    public sealed record Request(RequestId Id);

    public sealed record Response(string FullPath, string FileName, string ContentType);

    public sealed class Handler(
        InkarrDbContext db,
        LibraryPathOptions libraryPath) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var entity = await db.Requests
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);

            if (entity is null || string.IsNullOrWhiteSpace(entity.ImportedFilePath))
            {
                return Error.NotFound("file.not_found", "No downloadable eBook file is linked to this request.");
            }

            var safe = SafeFilePath.ResolveWithinRoot(libraryPath.LibraryDirectory, entity.ImportedFilePath);
            if (safe.IsError)
            {
                return safe.Errors;
            }

            if (!File.Exists(safe.Value))
            {
                return Error.NotFound("file.missing", "The eBook file no longer exists on disk.");
            }

            var fileName = Path.GetFileName(safe.Value);
            var contentType = Path.GetExtension(safe.Value).ToUpperInvariant() switch
            {
                ".EPUB" or ".KEPUB" => "application/epub+zip",
                ".PDF" => "application/pdf",
                _ => "application/octet-stream",
            };

            return new Response(safe.Value, fileName, contentType);
        }
    }
}
