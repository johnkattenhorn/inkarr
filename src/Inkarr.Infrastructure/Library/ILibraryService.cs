using ErrorOr;

namespace Inkarr.Infrastructure.Library;

public interface ILibraryService
{
    Task<IReadOnlyList<LibraryItem>> GetItemsAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken);
    Task<ErrorOr<LibraryTestResult>> TestConnectionAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken);
    Task TriggerScanAsync(LibraryRuntimeConfig config, CancellationToken cancellationToken);
    LibraryItem? FindMatch(IReadOnlyList<LibraryItem> items, string title, IReadOnlyList<string> authors, string? isbn13);
    void InvalidateCache();
}
