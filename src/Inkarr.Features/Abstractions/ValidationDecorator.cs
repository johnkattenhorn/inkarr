using ErrorOr;
using FluentValidation;

namespace Inkarr.Features.Abstractions;

internal sealed class ValidationDecorator<TRequest, TResponse>(
    IHandler<TRequest, TResponse> inner,
    IEnumerable<IValidator<TRequest>> validators) : IHandler<TRequest, TResponse>
{
    public async Task<ErrorOr<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        var list = validators as IValidator<TRequest>[] ?? [.. validators];
        if (list.Length == 0)
        {
            return await inner.HandleAsync(request, cancellationToken);
        }

        var context = new ValidationContext<TRequest>(request);
        var errors = new List<Error>();

        foreach (var validator in list)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);
            foreach (var failure in result.Errors)
            {
                errors.Add(Error.Validation(failure.PropertyName, failure.ErrorMessage));
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        return await inner.HandleAsync(request, cancellationToken);
    }
}
