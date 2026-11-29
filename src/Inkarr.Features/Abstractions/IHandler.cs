using ErrorOr;

namespace Inkarr.Features.Abstractions;

public interface IHandler<in TRequest, TResponse>
{
    Task<ErrorOr<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken);
}
