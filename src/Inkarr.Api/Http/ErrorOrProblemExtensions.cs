using ErrorOr;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Http;

internal static class ErrorOrProblemExtensions
{
    public static ProblemHttpResult ToProblem(this IReadOnlyList<Error> errors)
    {
        if (errors.Count == 0)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError);
        }

        if (errors.All(static e => e.Type == ErrorType.Validation))
        {
            var dict = errors
                .GroupBy(static e => e.Code, StringComparer.Ordinal)
                .ToDictionary(
                    static g => g.Key,
                    static g => g.Select(static e => e.Description).ToArray(),
                    StringComparer.Ordinal);

            return TypedResults.Problem(
                title: "One or more validation errors occurred.",
                statusCode: StatusCodes.Status400BadRequest,
                extensions: new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["errors"] = dict,
                });
        }

        var first = errors[0];
        var status = first.NumericType == StatusCodes.Status429TooManyRequests
            ? StatusCodes.Status429TooManyRequests
            : first.Type switch
            {
                ErrorType.Validation => StatusCodes.Status400BadRequest,
                ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status500InternalServerError,
            };

        return TypedResults.Problem(
            title: first.Code,
            detail: first.Description,
            statusCode: status);
    }
}
