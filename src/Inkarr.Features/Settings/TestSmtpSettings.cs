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
            var password = request.Password ?? string.Empty;
            if (string.IsNullOrEmpty(password))
            {
                var stored = await db.SmtpSettings
                    .AsNoTracking()
                    .FirstOrDefaultAsync(static s => s.Id == SmtpSettings.SingletonId, cancellationToken);
                if (stored is not null && !string.IsNullOrEmpty(stored.PasswordProtected))
                {
                    password = secrets.Unprotect(stored.PasswordProtected);
                }
            }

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
                request.MaxAttachmentMb <= 0 ? 45 : request.MaxAttachmentMb,
                clock.GetUtcNow());
            if (updated.IsError)
            {
                return updated.Errors;
            }

            var sent = await emailSender.TestConnectionAsync(
                new SmtpRuntimeConfig(password, temp),
                request.RecipientAddress,
                cancellationToken);
            if (sent.IsError)
            {
                return sent.Errors;
            }

            return new Response(true, $"Test email sent to {request.RecipientAddress.Trim()}.");
        }
    }
}
