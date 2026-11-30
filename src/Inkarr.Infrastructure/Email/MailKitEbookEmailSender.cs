using System.Globalization;
using System.Net.Sockets;
using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Infrastructure.Catalog;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Inkarr.Infrastructure.Email;

public sealed class MailKitEbookEmailSender : IEbookEmailSender
{
    private const int TimeoutMilliseconds = 20_000;

    public async Task<ErrorOr<Success>> TestConnectionAsync(
        SmtpRuntimeConfig config,
        string recipientAddress,
        CancellationToken cancellationToken)
    {
        if (!SmtpSettings.IsValidEmailAddress(recipientAddress))
        {
            return Error.Validation("smtp.invalid_recipient", "Enter a valid test recipient email address.");
        }

        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(config.Settings.FromName, config.Settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(recipientAddress.Trim()));
        message.Subject = "Inkarr SMTP test";
        message.Body = new TextPart("plain")
        {
            Text = "This is a test message from Inkarr confirming your SMTP configuration works.",
        };

        return await SendMessageAsync(config, message, cancellationToken);
    }

    public async Task<ErrorOr<Success>> SendEbookAsync(
        SmtpRuntimeConfig config,
        EbookEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (!SmtpSettings.IsValidEmailAddress(request.RecipientAddress))
        {
            return Error.Validation("smtp.invalid_recipient", "Kindle delivery email address is invalid.");
        }

        if (!SmtpSettings.IsKindleCompatibleExtension(request.FilePath))
        {
            return Error.Validation(
                "kindle.unsupported_format",
                "Send to Kindle supports EPUB and PDF files only.");
        }

        if (!File.Exists(request.FilePath))
        {
            return Error.NotFound("file.missing", "The eBook file no longer exists on disk.");
        }

        var maxBytes = config.Settings.MaxAttachmentMb * 1024L * 1024L;
        var fileInfo = new FileInfo(request.FilePath);
        if (fileInfo.Length > maxBytes)
        {
            return Error.Validation(
                "kindle.file_too_large",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"This eBook is too large to email ({fileInfo.Length / (1024d * 1024d):0.1} MB; limit is {config.Settings.MaxAttachmentMb} MB)."));
        }

        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(config.Settings.FromName, config.Settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(request.RecipientAddress.Trim()));
        message.Subject = string.IsNullOrWhiteSpace(request.PrimaryAuthor)
            ? request.Title
            : $"{request.Title} — {request.PrimaryAuthor}";

        var builder = new BodyBuilder
        {
            TextBody = $"Sent from Inkarr: {request.Title}",
        };
        var contentType = ContentType.Parse(request.ContentType);
        await using var stream = File.OpenRead(request.FilePath);
        await builder.Attachments.AddAsync(request.FileName, stream, contentType, cancellationToken);
        message.Body = builder.ToMessageBody();

        return await SendMessageAsync(config, message, cancellationToken);
    }

    private static async Task<ErrorOr<Success>> SendMessageAsync(
        SmtpRuntimeConfig config,
        MimeMessage message,
        CancellationToken cancellationToken)
    {
        var security = config.Settings.SecurityMode.ToUpperInvariant() switch
        {
            "SSLONCONNECT" => SecureSocketOptions.SslOnConnect,
            "NONE" => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls,
        };

        using var client = new SmtpClient { Timeout = TimeoutMilliseconds };
        try
        {
            await client.ConnectAsync(config.Settings.Host, config.Settings.Port, security, cancellationToken);
            if (!string.IsNullOrWhiteSpace(config.Settings.Username))
            {
                await client.AuthenticateAsync(config.Settings.Username, config.Password, cancellationToken);
            }

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(quit: true, cancellationToken);
            return Result.Success;
        }
        catch (AuthenticationException)
        {
            return Error.Validation("smtp.auth_failed", "SMTP server rejected the configured username or password.");
        }
        catch (Exception ex) when (ex is ProtocolException or ServiceNotConnectedException or ServiceNotAuthenticatedException or SocketException or IOException)
        {
            return UpstreamError.Transient("smtp.send_failed", "Unable to send email through the configured SMTP server.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("smtp.timeout", "SMTP delivery timed out.");
        }
    }
}
