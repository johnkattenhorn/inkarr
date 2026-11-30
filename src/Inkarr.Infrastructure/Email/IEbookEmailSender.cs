using ErrorOr;

namespace Inkarr.Infrastructure.Email;

public interface IEbookEmailSender
{
    Task<ErrorOr<Success>> TestConnectionAsync(
        SmtpRuntimeConfig config,
        string recipientAddress,
        CancellationToken cancellationToken);

    Task<ErrorOr<Success>> SendEbookAsync(
        SmtpRuntimeConfig config,
        EbookEmailRequest request,
        CancellationToken cancellationToken);
}
