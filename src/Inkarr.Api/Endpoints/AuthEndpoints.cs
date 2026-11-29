using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class AuthEndpoints
{
    internal sealed record AuthUserResponse(UserSummary User);
    internal sealed record LoginBody(string Username, string Password);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/setup", HandleSetupAsync)
            .WithName("SetupOwner")
            .WithSummary("Creates the initial owner account on first start.");

        group.MapPost("/login", HandleLoginAsync)
            .WithName("Login")
            .WithSummary("Signs in with username and password.");

        group.MapPost("/logout", HandleLogoutAsync)
            .WithName("Logout")
            .WithSummary("Ends the current session.");

        group.MapGet("/oidc/start", HandleOidcStartAsync)
            .WithName("StartOidcLogin")
            .WithSummary("Redirects the browser to the configured OIDC provider.");

        group.MapGet("/oidc/callback", HandleOidcCallbackAsync)
            .WithName("CompleteOidcLogin")
            .WithSummary("Handles the OIDC authorization code callback.");

        return app;
    }

    private static async Task<Results<Ok<AuthUserResponse>, ProblemHttpResult>> HandleSetupAsync(
        SetupOwner.Request body,
        HttpContext httpContext,
        IHandler<SetupOwner.Request, SetupOwner.Response> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(body, cancellationToken);
        if (result.IsError)
        {
            return result.Errors.ToProblem();
        }

        SessionCookieHelper.WriteSessionCookie(httpContext, result.Value.SessionToken);
        return TypedResults.Ok(new AuthUserResponse(result.Value.User));
    }

    private static async Task<Results<Ok<AuthUserResponse>, ProblemHttpResult>> HandleLoginAsync(
        LoginBody body,
        HttpContext httpContext,
        IHandler<LoginWithPassword.Request, LoginWithPassword.Response> handler,
        CancellationToken cancellationToken)
    {
        var req = new LoginWithPassword.Request(body.Username, body.Password, SessionCookieHelper.GetClientIp(httpContext));
        var result = await handler.HandleAsync(req, cancellationToken);
        if (result.IsError)
        {
            return result.Errors.ToProblem();
        }

        SessionCookieHelper.WriteSessionCookie(httpContext, result.Value.SessionToken);
        return TypedResults.Ok(new AuthUserResponse(result.Value.User));
    }

    private static async Task<Ok<LogoutSession.Response>> HandleLogoutAsync(
        HttpContext httpContext,
        IHandler<LogoutSession.Request, LogoutSession.Response> handler,
        CancellationToken cancellationToken)
    {
        var token = SessionCookieHelper.ReadSessionToken(httpContext);
        await handler.HandleAsync(new LogoutSession.Request(token), cancellationToken);
        SessionCookieHelper.ClearSessionCookie(httpContext);
        return TypedResults.Ok(new LogoutSession.Response(SignedOut: true));
    }

    private static async Task<RedirectHttpResult> HandleOidcStartAsync(
        HttpContext httpContext,
        IHandler<StartOidcLogin.Request, StartOidcLogin.Response> handler,
        CancellationToken cancellationToken)
    {
        var scheme = httpContext.Request.Scheme;
        var host = httpContext.Request.Host.ToUriComponent();
        var callback = new Uri($"{scheme}://{host}/api/auth/oidc/callback", UriKind.Absolute);

        var result = await handler.HandleAsync(new StartOidcLogin.Request(callback), cancellationToken);
        if (result.IsError)
        {
            return TypedResults.Redirect($"/?sso_error={Uri.EscapeDataString(result.FirstError.Code)}");
        }

        return TypedResults.Redirect(result.Value.AuthorizationUrl.AbsoluteUri);
    }

    private static async Task<RedirectHttpResult> HandleOidcCallbackAsync(
        string? state,
        string? code,
        string? error,
        HttpContext httpContext,
        IHandler<CompleteOidcLogin.Request, CompleteOidcLogin.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(state) || string.IsNullOrEmpty(code))
        {
            var reason = string.IsNullOrEmpty(error) ? "oidc.callback_incomplete" : error;
            return TypedResults.Redirect($"/?sso_error={Uri.EscapeDataString(reason)}");
        }

        var result = await handler.HandleAsync(new CompleteOidcLogin.Request(state, code), cancellationToken);
        if (result.IsError)
        {
            return TypedResults.Redirect($"/?sso_error={Uri.EscapeDataString(result.FirstError.Code)}");
        }

        SessionCookieHelper.WriteSessionCookie(httpContext, result.Value.SessionToken);
        return TypedResults.Redirect("/");
    }
}
