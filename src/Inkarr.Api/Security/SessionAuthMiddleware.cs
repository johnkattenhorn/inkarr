using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;

namespace Inkarr.Api.Security;

internal sealed class SessionAuthMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        IHandler<ResolveSession.Request, ResolveSession.Response> resolver)
    {
        var token = SessionCookieHelper.ReadSessionToken(context);
        if (token is not null)
        {
            var result = await resolver.HandleAsync(new ResolveSession.Request(token), context.RequestAborted);
            if (!result.IsError)
            {
                SessionCookieHelper.SetCurrentUser(context, result.Value.User);
            }
        }

        await next(context);
    }
}
