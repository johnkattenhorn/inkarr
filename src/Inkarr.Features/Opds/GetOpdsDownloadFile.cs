using ErrorOr;
using Inkarr.Domain.Files;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Library;

namespace Inkarr.Features.Opds;

public static class GetOpdsDownloadFile
{
    public sealed record Request(string Key);

    public sealed record Response(string FullPath, string FileName, string ContentType);

    public sealed class Handler(LibraryPathOptions libraryPath) : IHandler<Request, Response>
    {
        public Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            if (!OpdsKeyCodec.TryDecodeRelativePath(request.Key, out var relativePath))
            {
                return Task.FromResult<ErrorOr<Response>>(Error.Validation("opds.invalid_key", "Invalid OPDS book key."));
            }

            var safe = SafeLocalFile.ResolveExistingWithinRoot(libraryPath.LibraryDirectory, relativePath);
            if (safe.IsError)
            {
                return Task.FromResult<ErrorOr<Response>>(safe.Errors);
            }

            var fileName = Path.GetFileName(safe.Value);
            var contentType = SafeFilePath.GetContentType(safe.Value);
            return Task.FromResult<ErrorOr<Response>>(new Response(safe.Value, fileName, contentType));
        }
    }
}
