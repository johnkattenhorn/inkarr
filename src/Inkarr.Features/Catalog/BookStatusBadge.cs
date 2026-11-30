using Inkarr.Domain.Requests;

namespace Inkarr.Features.Catalog;

public sealed record BookStatusBadge(
    string State,
    RequestId? RequestId,
    double Progress,
    string? ReadLink,
    bool CanDownload,
    string? LibraryProvider,
    string? DownloadFormat = null);
