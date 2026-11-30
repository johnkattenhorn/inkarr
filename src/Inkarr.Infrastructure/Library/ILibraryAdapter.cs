using ErrorOr;

namespace Inkarr.Infrastructure.Library;

public interface ILibraryAdapter
{
    string ProviderName { get; }
    string SuccessSummary { get; }
    Task<ErrorOr<IReadOnlyList<LibraryItem>>> FetchItemsAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken);
    Task TriggerScanAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken);
}
