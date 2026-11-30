using System.Globalization;
using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Features.Catalog;
using Inkarr.Infrastructure.Email;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Delivery;

public static class SendBookToKindle
{
    private const int MaxSendsPerWindow = 10;
    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(10);

    public sealed record Request(UserSummary Actor, BookRef BookRef);

    public sealed record Response(bool Sent, string RecipientAddress, string FileName);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IHandler<GetBookDownloadFile.Request, GetBookDownloadFile.Response> downloadFileHandler,
        IEbookEmailSender emailSender,
        IRateLimiter rateLimiter) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var userKey = request.Actor.Id.Value.ToString("N");
            if (rateLimiter.IsBlocked("kindle-send", userKey, MaxSendsPerWindow, RateWindow))
            {
                return Error.Custom(429, "kindle.rate_limited", "Too many Send to Kindle deliveries in a short period. Try again later.");
            }

            var smtp = await db.SmtpSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static s => s.Id == SmtpSettings.SingletonId, cancellationToken);
            if (smtp is null || !smtp.Enabled)
            {
                return Error.Validation("smtp.disabled", "Email delivery (SMTP) is not configured by your administrator.");
            }

            var profile = await db.ReaderProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == request.Actor.Id, cancellationToken);
            if (profile is null || string.IsNullOrWhiteSpace(profile.KindleEmail))
            {
                return Error.Validation("kindle.email_missing", "Add your Kindle email address on the My Reader page first.");
            }

            var fileRes = await downloadFileHandler.HandleAsync(new GetBookDownloadFile.Request(request.BookRef), cancellationToken);
            if (fileRes.IsError)
            {
                return fileRes.Errors;
            }

            var file = fileRes.Value;
            var validation = ValidateFileForKindle(file.FullPath, smtp.MaxAttachmentMb);
            if (validation.IsError)
            {
                return validation.Errors;
            }

            var password = string.IsNullOrEmpty(smtp.PasswordProtected)
                ? string.Empty
                : secrets.Unprotect(smtp.PasswordProtected);

            var title = Path.GetFileNameWithoutExtension(file.FileName);
            rateLimiter.RecordAttempt("kindle-send", userKey, RateWindow);

            var sent = await emailSender.SendEbookAsync(
                new SmtpRuntimeConfig(password, smtp),
                new EbookEmailRequest(profile.KindleEmail, title, string.Empty, file.FullPath, file.FileName, file.ContentType),
                cancellationToken);
            return sent.IsError ? sent.Errors : new Response(true, profile.KindleEmail, file.FileName);
        }

        private static ErrorOr<Success> ValidateFileForKindle(string fullPath, int maxAttachmentMb)
        {
            if (!SmtpSettings.IsKindleCompatibleExtension(fullPath))
            {
                return Error.Validation("kindle.unsupported_format", "Send to Kindle supports EPUB and PDF files only.");
            }

            var maxBytes = maxAttachmentMb * 1024L * 1024L;
            var fileLength = new FileInfo(fullPath).Length;
            if (fileLength > maxBytes)
            {
                return Error.Validation(
                    "kindle.file_too_large",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"This eBook is too large to email ({fileLength / (1024d * 1024d):0.1} MB; limit is {maxAttachmentMb} MB)."));
            }

            return Result.Success;
        }
    }
}
