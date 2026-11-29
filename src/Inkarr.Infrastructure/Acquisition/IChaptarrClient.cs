using ErrorOr;
using Inkarr.Domain.Books;

namespace Inkarr.Infrastructure.Acquisition;

public interface IChaptarrClient
{
    Task<ErrorOr<ChaptarrTestResult>> TestConnectionAsync(string serverAddress, string apiKey, CancellationToken cancellationToken);

    Task<ErrorOr<ChaptarrHandoffResult>> SendBookAsync(
        ChaptarrRuntimeConfig config,
        BookRef bookRef,
        string title,
        string primaryAuthor,
        string? isbn13,
        CancellationToken cancellationToken);

    Task<ErrorOr<ChaptarrQueueStatus>> GetStatusAsync(ChaptarrRuntimeConfig config, int chaptarrBookId, CancellationToken cancellationToken);

    Task<ErrorOr<Success>> TriggerSearchAsync(ChaptarrRuntimeConfig config, int chaptarrBookId, CancellationToken cancellationToken);
}
