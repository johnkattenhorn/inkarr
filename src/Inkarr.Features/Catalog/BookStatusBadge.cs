using Inkarr.Domain.Requests;

namespace Inkarr.Features.Catalog;

public sealed record BookStatusBadge(string State, RequestId? RequestId, double Progress);
