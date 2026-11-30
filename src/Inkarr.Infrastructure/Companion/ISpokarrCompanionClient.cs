using ErrorOr;
using Inkarr.Domain.Books;

namespace Inkarr.Infrastructure.Companion;

public interface ISpokarrCompanionClient
{
    Task<ErrorOr<SpokarrTestResult>> TestAsync(
        SpokarrRuntimeConfig config,
        CancellationToken cancellationToken);

    Task<ErrorOr<AudiobookCandidate?>> LookupAsync(
        SpokarrRuntimeConfig config,
        string title,
        string primaryAuthor,
        CancellationToken cancellationToken);

    Task<ErrorOr<SpokarrRequestResult>> RequestAudiobookAsync(
        SpokarrRuntimeConfig config,
        string asin,
        string? title,
        string? primaryAuthor,
        CancellationToken cancellationToken);
}
