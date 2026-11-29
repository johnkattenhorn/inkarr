namespace Inkarr.Api.Security;

internal sealed class RequireManageRequestsFilter : IEndpointFilter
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

        if (!user.ManageRequests)
        {
            return ValueTask.FromResult<object?>(TypedResults.Problem(
                title: "auth.forbidden",
                detail: "Manage requests permission is required.",
                statusCode: StatusCodes.Status403Forbidden));
        }

        return next(context);
    }
}
