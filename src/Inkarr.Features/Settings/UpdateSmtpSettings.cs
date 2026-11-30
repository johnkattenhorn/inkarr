using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class UpdateSmtpSettings
{
    public sealed record Request(
        bool Enabled,
        string Host,
        int Port,
        string SecurityMode,
        string Username,
        string? Password,
        bool ClearPassword,
        string FromAddress,
        string FromName,
        int MaxAttachmentMb);

    public sealed record Response(GetSmtpSettings.Response Settings);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            var entity = await db.SmtpSettings
                .AsTracking()
                .FirstOrDefaultAsync(static x => x.Id == SmtpSettings.SingletonId, cancellationToken);
            var isNew = entity is null;
            entity ??= SmtpSettings.CreateDefault(now);

            var passwordRes = ResolveProtectedPassword(entity, isNew, request, secrets);
            if (passwordRes.IsError)
            {
                return passwordRes.Errors;
            }

            var updated = entity.Update(
                request.Enabled,
                request.Host,
                request.Port,
                request.SecurityMode,
                request.Username,
                passwordRes.Value,
                request.FromAddress,
                request.FromName,
                request.MaxAttachmentMb,
                now);
            if (updated.IsError)
            {
                return updated.Errors;
            }

            if (isNew)
            {
                db.SmtpSettings.Add(entity);
            }

            await db.SaveChangesAsync(cancellationToken);
            return new Response(GetSmtpSettings.Handler.FromEntity(entity));
        }

        private static ErrorOr<string?> ResolveProtectedPassword(
            SmtpSettings existing,
            bool isNew,
            Request request,
            ISecretProtector secrets)
        {
            if (request.ClearPassword)
            {
                return string.Empty;
            }

            if (!string.IsNullOrEmpty(request.Password))
            {
                return secrets.Protect(request.Password);
            }

            if (!isNew
                && !string.IsNullOrEmpty(existing.PasswordProtected)
                && EndpointOrSecurityChanged(existing, request))
            {
                var cleanUser = SmtpSettings.SanitizeSingleLine(request.Username, string.Empty);
                if (request.Enabled && !string.IsNullOrEmpty(cleanUser))
                {
                    return Error.Validation(
                        "smtp.password_required",
                        "Re-enter the SMTP password when changing host, port, username, or security mode.");
                }

                return string.Empty;
            }

            return (string?)null;
        }

        internal static bool EndpointOrSecurityChanged(SmtpSettings stored, string host, int port, string username, string securityMode)
        {
            var cleanHost = host.Trim();
            var cleanUser = SmtpSettings.SanitizeSingleLine(username, string.Empty);
            var cleanMode = securityMode.Trim();
            var tlsDowngraded = !string.Equals(stored.SecurityMode, "None", StringComparison.OrdinalIgnoreCase)
                && string.Equals(cleanMode, "None", StringComparison.OrdinalIgnoreCase);

            return !string.Equals(stored.Host, cleanHost, StringComparison.OrdinalIgnoreCase)
                || stored.Port != port
                || !string.Equals(stored.Username, cleanUser, StringComparison.Ordinal)
                || tlsDowngraded;
        }

        private static bool EndpointOrSecurityChanged(SmtpSettings stored, Request request) =>
            EndpointOrSecurityChanged(stored, request.Host, request.Port, request.Username, request.SecurityMode);
    }
}
