using System.Globalization;
using System.Net;
using System.Net.Sockets;
using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Library;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Inkarr.Infrastructure.Email;

public sealed class MailKitEbookEmailSender : IEbookEmailSender
{
    private const int SocketTimeoutMilliseconds = 20_000;
    private static readonly TimeSpan OverallTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan GateWaitTimeout = TimeSpan.FromSeconds(5);
    private static readonly SemaphoreSlim ConcurrencyGate = new(2, 2);

    public async Task<ErrorOr<Success>> TestConnectionAsync(
        SmtpRuntimeConfig config,
        string recipientAddress,
        CancellationToken cancellationToken)
    {
        if (!SmtpSettings.IsValidEmailAddress(recipientAddress))
        {
            return Error.Validation("smtp.invalid_recipient", "Enter a valid test recipient email address.");
        }

        if (!SmtpSettings.IsValidEmailAddress(config.Settings.FromAddress))
        {
            return Error.Validation("smtp.invalid_from", "Configured From email address is invalid.");
        }

        var messageRes = TryBuildTestMessage(config.Settings, recipientAddress);
        if (messageRes.IsError)
        {
            return messageRes.Errors;
        }

        using var message = messageRes.Value;
        return await SendWithLimitsAsync(config, message, cancellationToken);
    }

    public async Task<ErrorOr<Success>> SendEbookAsync(
        SmtpRuntimeConfig config,
        EbookEmailRequest request,
        CancellationToken cancellationToken)
    {
        var precheck = ValidateEbookRequest(config.Settings, request);
        if (precheck.IsError)
        {
            return precheck.Errors;
        }

        try
        {
            await using var stream = File.OpenRead(request.FilePath);
            var messageRes = TryBuildEbookMessage(config.Settings, request, stream);
            if (messageRes.IsError)
            {
                return messageRes.Errors;
            }

            using var message = messageRes.Value;
            return await SendWithLimitsAsync(config, message, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Error.NotFound("file.unreadable", "Unable to read the eBook file from disk.");
        }
    }

    private static ErrorOr<Success> ValidateEbookRequest(SmtpSettings settings, EbookEmailRequest request)
    {
        if (!SmtpSettings.IsValidEmailAddress(request.RecipientAddress))
        {
            return Error.Validation("smtp.invalid_recipient", "Kindle delivery email address is invalid.");
        }

        if (!SmtpSettings.IsValidEmailAddress(settings.FromAddress))
        {
            return Error.Validation("smtp.invalid_from", "Configured From email address is invalid.");
        }

        if (!SmtpSettings.IsKindleCompatibleExtension(request.FilePath))
        {
            return Error.Validation("kindle.unsupported_format", "Send to Kindle supports EPUB and PDF files only.");
        }

        if (!File.Exists(request.FilePath))
        {
            return Error.NotFound("file.missing", "The eBook file no longer exists on disk.");
        }

        var maxBytes = settings.MaxAttachmentMb * 1024L * 1024L;
        var fileInfo = new FileInfo(request.FilePath);
        if (fileInfo.Length > maxBytes)
        {
            return Error.Validation(
                "kindle.file_too_large",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"This eBook is too large to email ({fileInfo.Length / (1024d * 1024d):0.1} MB; limit is {settings.MaxAttachmentMb} MB)."));
        }

        return SafeLocalFile.VerifyKindleContent(request.FilePath);
    }

    private static ErrorOr<MimeMessage> TryBuildTestMessage(SmtpSettings settings, string recipientAddress)
    {
        var message = new MimeMessage();
        try
        {
            message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
            message.To.Add(MailboxAddress.Parse(recipientAddress.Trim()));
            message.Subject = "Inkarr SMTP test";
            message.Body = new TextPart("plain")
            {
                Text = "This is a test message from Inkarr confirming your SMTP configuration works.",
            };
            return message;
        }
        catch (Exception ex) when (ex is ParseException or ArgumentException)
        {
            message.Dispose();
            return Error.Validation("smtp.invalid_message", "Email address or header metadata is invalid.");
        }
    }

    private static ErrorOr<MimeMessage> TryBuildEbookMessage(
        SmtpSettings settings,
        EbookEmailRequest request,
        Stream attachmentStream)
    {
        var message = new MimeMessage();
        try
        {
            var cleanTitle = SmtpSettings.SanitizeSingleLine(request.Title, "eBook");
            var cleanAuthor = SmtpSettings.SanitizeSingleLine(request.PrimaryAuthor, string.Empty);
            message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress));
            message.To.Add(MailboxAddress.Parse(request.RecipientAddress.Trim()));
            message.Subject = string.IsNullOrEmpty(cleanAuthor) ? cleanTitle : $"{cleanTitle} — {cleanAuthor}";

            var contentType = ContentType.Parse(request.ContentType);
            var attachment = new MimePart(contentType)
            {
                Content = new MimeContent(attachmentStream),
                ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
                ContentTransferEncoding = ContentEncoding.Base64,
                FileName = SmtpSettings.SanitizeSingleLine(request.FileName, "book.epub"),
            };

            var body = new Multipart("mixed")
            {
                new TextPart("plain") { Text = $"Sent from Inkarr: {cleanTitle}" },
                attachment,
            };
            message.Body = body;
            return message;
        }
        catch (Exception ex) when (ex is ParseException or ArgumentException)
        {
            message.Dispose();
            return Error.Validation("smtp.invalid_message", "Email headers or attachment metadata are invalid.");
        }
    }

    private static async Task<ErrorOr<Success>> SendWithLimitsAsync(
        SmtpRuntimeConfig config,
        MimeMessage message,
        CancellationToken cancellationToken)
    {
        var hostCheck = await ValidateTargetHostAsync(config, cancellationToken);
        if (hostCheck.IsError)
        {
            return hostCheck.Errors;
        }

        if (!await ConcurrencyGate.WaitAsync(GateWaitTimeout, cancellationToken))
        {
            return Error.Custom(429, "smtp.busy", "Email delivery is busy. Try again in a moment.");
        }

        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(OverallTimeout);
            return await SendMessageAsync(config, message, deadline.Token, cancellationToken);
        }
        finally
        {
            ConcurrencyGate.Release();
        }
    }

    private static async Task<ErrorOr<Success>> ValidateTargetHostAsync(
        SmtpRuntimeConfig config,
        CancellationToken cancellationToken)
    {
        IPAddress[] addresses;
        if (IPAddress.TryParse(config.Settings.Host, out var literal))
        {
            addresses = [literal];
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(config.Settings.Host, cancellationToken);
            }
            catch (Exception ex) when (ex is SocketException or ArgumentException)
            {
                return UpstreamError.Transient("smtp.dns_failed", "Unable to resolve the configured SMTP host.");
            }
        }

        if (addresses.Length == 0)
        {
            return UpstreamError.Transient("smtp.dns_failed", "Unable to resolve the configured SMTP host.");
        }

        var allLoopback = true;
        foreach (var raw in addresses)
        {
            var ip = raw.IsIPv4MappedToIPv6 ? raw.MapToIPv4() : raw;
            if (IsRestrictedAddress(ip))
            {
                return Error.Forbidden("smtp.forbidden_host", "SMTP host resolves to a restricted network address.");
            }

            if (!IPAddress.IsLoopback(ip))
            {
                allLoopback = false;
            }
        }

        var hasCredentials = !string.IsNullOrWhiteSpace(config.Settings.Username) || !string.IsNullOrEmpty(config.Password);
        if (string.Equals(config.Settings.SecurityMode, "None", StringComparison.OrdinalIgnoreCase)
            && hasCredentials
            && !allLoopback)
        {
            return Error.Validation(
                "smtp.cleartext_auth_forbidden",
                "SMTP authentication requires StartTls or SslOnConnect unless connecting to loopback.");
        }

        return Result.Success;
    }

    private static bool IsRestrictedAddress(IPAddress ip)
    {
        if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = ip.GetAddressBytes();
            var isLinkLocal = bytes[0] == 169 && bytes[1] == 254;
            var isMulticast = bytes[0] is >= 224 and <= 239;
            var isZeroNet = bytes[0] == 0;
            return isLinkLocal || isMulticast || isZeroNet;
        }

        return ip.IsIPv6LinkLocal || ip.IsIPv6Multicast || ip.IsIPv6SiteLocal;
    }

    private static async Task<ErrorOr<Success>> SendMessageAsync(
        SmtpRuntimeConfig config,
        MimeMessage message,
        CancellationToken operationToken,
        CancellationToken callerToken)
    {
        var security = config.Settings.SecurityMode.ToUpperInvariant() switch
        {
            "SSLONCONNECT" => SecureSocketOptions.SslOnConnect,
            "NONE" => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls,
        };

        using var client = new SmtpClient { Timeout = SocketTimeoutMilliseconds };
        try
        {
            await client.ConnectAsync(config.Settings.Host, config.Settings.Port, security, operationToken);
            if (!string.IsNullOrWhiteSpace(config.Settings.Username))
            {
                await client.AuthenticateAsync(config.Settings.Username, config.Password, operationToken);
            }

            await client.SendAsync(message, operationToken);
            await client.DisconnectAsync(quit: true, operationToken);
            return Result.Success;
        }
        catch (MailKit.Security.AuthenticationException)
        {
            return Error.Validation("smtp.auth_failed", "SMTP server rejected the configured username or password.");
        }
        catch (Exception ex) when (ex is SslHandshakeException or System.Security.Authentication.AuthenticationException)
        {
            return UpstreamError.Transient("smtp.tls_failed", "TLS handshake with the SMTP server failed.");
        }
        catch (Exception ex) when (ex is ProtocolException or ServiceNotConnectedException or ServiceNotAuthenticatedException or SocketException or IOException)
        {
            return UpstreamError.Transient("smtp.send_failed", "Unable to send email through the configured SMTP server.");
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            return UpstreamError.Transient("smtp.timeout", "SMTP delivery timed out.");
        }
    }
}
