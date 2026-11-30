using System.Security.Cryptography;
using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Email;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class TestSmtpSettings
{
    public sealed record Request(
        string Host,
        int Port,
        string SecurityMode,
        string Username,
        string? Password,
        string FromAddress,
        string FromName,
        int MaxAttachmentMb,
        string RecipientAddress);

    public sealed record Response(bool Sent, string Message);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        IEbookEmailSender emailSender,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var temp = SmtpSettings.CreateDefault(clock.GetUtcNow());
            var updated = temp.Update(
                enabled: true,
                request.Host,
                request.Port,
                request.SecurityMode,
                request.Username,
                protectedPassword: null,
                request.FromAddress,
                request.FromName,
                request.MaxAttachmentMb,
                clock.GetUtcNow());
            if (updated.IsError)
            {
                return updated.Errors;
            }

            var passwordRes = await ResolvePasswordAsync(request, cancellationToken);
            if (passwordRes.IsError)
            {
                return passwordRes.Errors;
            }

            var sent = await emailSender.TestConnectionAsync(
                new SmtpRuntimeConfig(passwordRes.Value, temp),
                request.RecipientAddress,
                cancellationToken);
            if (sent.IsError)
            {
                return sent.Errors;
            }

            return new Response(true, $"Test email sent to {request.RecipientAddress.Trim()}.");
        }

        private async Task<ErrorOr<string>> ResolvePasswordAsync(Request request, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrEmpty(request.Password))
            {
                return request.Password;
            }

            var stored = await db.SmtpSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static s => s.Id == SmtpSettings.SingletonId, cancellationToken);
            if (stored is null || string.IsNullOrEmpty(stored.PasswordProtected))
            {
                return string.Empty;
            }

            if (UpdateSmtpSettings.Handler.EndpointOrSecurityChanged(
                    stored,
                    request.Host,
                    request.Port,
                    request.Username,
                    request.SecurityMode))
            {
                if (!string.IsNullOrWhiteSpace(request.Username))
                {
                    return Error.Validation(
                        "smtp.password_required",
                        "Re-enter the SMTP password when testing a different host, port, username, or security mode.");
                }

                return string.Empty;
            }

            try
            {
                return secrets.Unprotect(stored.PasswordProtected);
            }
            catch (CryptographicException)
            {
                return Error.Validation(
                    "smtp.password_corrupted",
                    "Stored SMTP password could not be decrypted. Re-enter and save your password.");
            }
        }
    }
}
