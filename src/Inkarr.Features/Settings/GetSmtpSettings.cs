using ErrorOr;
using Inkarr.Domain.Settings;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Settings;

public static class GetSmtpSettings
{
    public sealed record Request;

    public sealed record Response(
        bool Enabled,
        string Host,
        int Port,
        string SecurityMode,
        string Username,
        bool HasPassword,
        string FromAddress,
        string FromName,
        int MaxAttachmentMb);

    public sealed class Handler(
        InkarrDbContext db,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var s = await db.SmtpSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(static x => x.Id == SmtpSettings.SingletonId, cancellationToken)
                ?? SmtpSettings.CreateDefault(clock.GetUtcNow());

            return FromEntity(s);
        }

        internal static Response FromEntity(SmtpSettings s) =>
            new(
                s.Enabled,
                s.Host,
                s.Port,
                s.SecurityMode,
                s.Username,
                HasPassword: !string.IsNullOrEmpty(s.PasswordProtected),
                s.FromAddress,
                s.FromName,
                s.MaxAttachmentMb);
    }
}
