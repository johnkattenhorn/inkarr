using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Catalog;
using Inkarr.Infrastructure.Library;

namespace Inkarr.Features.Reader;

public static class GetReaderFile
{
    public sealed record Request(BookRef BookRef);

    public sealed record Response(
        string FullPath,
        string FileName,
        string ContentType,
        string EntityTag,
        DateTimeOffset LastModifiedUtc);

    public sealed class Handler(
        IHandler<GetBookDownloadFile.Request, GetBookDownloadFile.Response> downloadFileHandler)
        : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var fileRes = await downloadFileHandler.HandleAsync(
                new GetBookDownloadFile.Request(request.BookRef),
                cancellationToken);
            if (fileRes.IsError)
            {
                return fileRes.Errors;
            }

            var file = fileRes.Value;
            var epubCheck = SafeLocalFile.VerifyEpubContent(file.FullPath);
            if (epubCheck.IsError)
            {
                return epubCheck.Errors;
            }

            var info = new FileInfo(file.FullPath);
            var lastModified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
            var fingerprint = string.Create(
                CultureInfo.InvariantCulture,
                $"{file.FullPath}:{info.Length}:{info.LastWriteTimeUtc.Ticks}");
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint)))[..16];

            return new Response(
                file.FullPath,
                file.FileName,
                file.ContentType,
                $"\"{hash}\"",
                lastModified);
        }
    }
}
