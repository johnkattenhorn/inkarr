using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Inkarr.Domain.Files;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Settings;
using Inkarr.Infrastructure.Email;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Inkarr.Features.Delivery;

internal static partial class AutoSendToKindleHelper
{
    private static readonly TimeSpan AutoSendTimeout = TimeSpan.FromSeconds(30);

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Best-effort auto-send must never prevent a completed book request from becoming Available.")]
    public static async Task TryAutoSendAsync(
        InkarrDbContext db,
        ISecretProtector secrets,
        IEbookEmailSender emailSender,
        string libraryDirectory,
        BookRequest item,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(item.ImportedFilePath))
        {
            return;
        }

        try
        {
            var smtp = await db.SmtpSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static s => s.Id == SmtpSettings.SingletonId, cancellationToken);
            if (smtp is null || !smtp.Enabled)
            {
                return;
            }

            var isActiveUser = await db.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == item.RequestedBy && !u.IsDisabled, cancellationToken);
            if (!isActiveUser)
            {
                return;
            }

            var profile = await db.ReaderProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == item.RequestedBy, cancellationToken);
            if (profile is null || !profile.AutoSendToKindle || string.IsNullOrWhiteSpace(profile.KindleEmail))
            {
                return;
            }

            var safe = SafeLocalFile.ResolveExistingWithinRoot(libraryDirectory, item.ImportedFilePath);
            if (safe.IsError || !SmtpSettings.IsKindleCompatibleExtension(safe.Value))
            {
                return;
            }

            if (new FileInfo(safe.Value).Length > smtp.MaxAttachmentMb * 1024L * 1024L
                || SafeLocalFile.VerifyKindleContent(safe.Value).IsError)
            {
                return;
            }

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(AutoSendTimeout);
            await DispatchEmailAsync(secrets, emailSender, smtp, profile.KindleEmail, item, safe.Value, logger, deadline.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (logger is not null)
            {
                LogAutoSendException(logger, item.Id.Value, ex);
            }
        }
    }

    private static async Task DispatchEmailAsync(
        ISecretProtector secrets,
        IEbookEmailSender emailSender,
        SmtpSettings smtp,
        string recipientAddress,
        BookRequest item,
        string filePath,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        string password;
        try
        {
            password = string.IsNullOrEmpty(smtp.PasswordProtected)
                ? string.Empty
                : secrets.Unprotect(smtp.PasswordProtected);
        }
        catch (CryptographicException ex)
        {
            if (logger is not null)
            {
                LogAutoSendException(logger, item.Id.Value, ex);
            }

            return;
        }

        var cleanTitle = SmtpSettings.SanitizeSingleLine(item.Title, "eBook");
        var cleanAuthor = SmtpSettings.SanitizeSingleLine(item.PrimaryAuthor, string.Empty);
        var fileName = SafeFilePath.BuildDownloadFileName(cleanTitle, cleanAuthor, filePath);
        var contentType = SafeFilePath.GetContentType(filePath);

        var result = await emailSender.SendEbookAsync(
            new SmtpRuntimeConfig(password, smtp),
            new EbookEmailRequest(recipientAddress, cleanTitle, cleanAuthor, filePath, fileName, contentType),
            cancellationToken);

        if (result.IsError && logger is not null)
        {
            LogAutoSendFailed(logger, item.Id.Value, result.FirstError.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Best-effort Kindle auto-send failed for request {RequestId} ({ErrorCode})")]
    private static partial void LogAutoSendFailed(ILogger logger, Guid requestId, string errorCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Best-effort Kindle auto-send threw for request {RequestId}")]
    private static partial void LogAutoSendException(ILogger logger, Guid requestId, Exception exception);
}
