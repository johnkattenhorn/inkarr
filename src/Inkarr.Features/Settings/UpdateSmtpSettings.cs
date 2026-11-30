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

            string? protectedPassword = null;
            if (request.ClearPassword)
            {
                protectedPassword = string.Empty;
            }
            else if (!string.IsNullOrEmpty(request.Password))
            {
                protectedPassword = secrets.Protect(request.Password);
            }

            var updated = entity.Update(
                request.Enabled,
                request.Host,
                request.Port,
                request.SecurityMode,
                request.Username,
                protectedPassword,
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
    }
}
