namespace Inkarr.Api.Security;

internal sealed class RequireSignedInFilter : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var user = SessionCookieHelper.GetCurrentUser(context.HttpContext);
        if (user is null)
        {
            return ValueTask.FromResult<object?>(TypedResults.Problem(
                title: "auth.unauthorized",
                detail: "Sign in to access this resource.",
                statusCode: StatusCodes.Status401Unauthorized));
        }

        return next(context);
    }
}
