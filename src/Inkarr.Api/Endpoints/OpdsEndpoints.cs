using System.Net.Http.Headers;
using System.Text;
using ErrorOr;
using Inkarr.Api.Http;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Auth;
using Inkarr.Features.Opds;
using Inkarr.Features.Profile;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;

namespace Inkarr.Api.Endpoints;

internal static class OpdsEndpoints
{
    public static IEndpointRouteBuilder MapOpdsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/opds")
            .ExcludeFromDescription();

        group.MapGet("/", (HttpContext ctx, IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> auth, IHandler<GetOpdsFeed.Request, GetOpdsFeed.Response> feed, CancellationToken ct) =>
            HandleFeedAsync(ctx, "root", null, 1, 50, auth, feed, ct));

        group.MapGet("/my-requests", (HttpContext ctx, IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> auth, IHandler<GetOpdsFeed.Request, GetOpdsFeed.Response> feed, CancellationToken ct) =>
            HandleFeedAsync(ctx, "my-requests", null, 1, 50, auth, feed, ct));

        group.MapGet("/recent", (HttpContext ctx, IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> auth, IHandler<GetOpdsFeed.Request, GetOpdsFeed.Response> feed, CancellationToken ct) =>
            HandleFeedAsync(ctx, "recent", null, 1, 50, auth, feed, ct));

        group.MapGet("/all", (int? page, int? pageSize, HttpContext ctx, IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> auth, IHandler<GetOpdsFeed.Request, GetOpdsFeed.Response> feed, CancellationToken ct) =>
            HandleFeedAsync(ctx, "all", null, page ?? 1, pageSize ?? 50, auth, feed, ct));

        group.MapGet("/search", (string? q, HttpContext ctx, IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> auth, IHandler<GetOpdsFeed.Request, GetOpdsFeed.Response> feed, CancellationToken ct) =>
            HandleFeedAsync(ctx, "search", q, 1, 50, auth, feed, ct));

        group.MapGet("/opensearch.xml", (HttpContext ctx, IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> auth, IHandler<GetOpdsFeed.Request, GetOpdsFeed.Response> feed, CancellationToken ct) =>
            HandleFeedAsync(ctx, "opensearch", null, 1, 50, auth, feed, ct));

        group.MapGet("/books/{key}/download", HandleDownloadAsync);

        group.MapGet("/{**slug}", HandleNotFoundAsync);

        return app;
    }

    private static async Task<IResult> HandleNotFoundAsync(
        HttpContext httpContext,
        IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> authHandler,
        CancellationToken cancellationToken)
    {
        ApplyOpdsSecurityHeaders(httpContext);
        var auth = await AuthenticateAsync(httpContext, authHandler, cancellationToken);
        return auth.IsError
            ? BuildAuthFailure(httpContext, auth.Errors)
            : TypedResults.Problem("OPDS resource not found.", statusCode: StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleFeedAsync(
        HttpContext httpContext,
        string feedKind,
        string? query,
        int page,
        int pageSize,
        IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> authHandler,
        IHandler<GetOpdsFeed.Request, GetOpdsFeed.Response> feedHandler,
        CancellationToken cancellationToken)
    {
        ApplyOpdsSecurityHeaders(httpContext);
        var auth = await AuthenticateAsync(httpContext, authHandler, cancellationToken);
        if (auth.IsError)
        {
            return BuildAuthFailure(httpContext, auth.Errors);
        }

        // Root-relative links avoid trusting incoming Host or X-Forwarded-Proto headers.
        var basePath = httpContext.Request.PathBase.ToUriComponent();
        var req = new GetOpdsFeed.Request(auth.Value.Id, feedKind, basePath, query, page, pageSize);
        var result = await feedHandler.HandleAsync(req, cancellationToken);
        return result.Match<IResult>(
            static ok => TypedResults.Content(ok.Xml, ok.ContentType, Encoding.UTF8),
            static errors => errors.ToProblem());
    }

    private static async Task<IResult> HandleDownloadAsync(
        string key,
        HttpContext httpContext,
        IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> authHandler,
        IHandler<GetOpdsDownloadFile.Request, GetOpdsDownloadFile.Response> fileHandler,
        CancellationToken cancellationToken)
    {
        ApplyOpdsSecurityHeaders(httpContext);
        var auth = await AuthenticateAsync(httpContext, authHandler, cancellationToken);
        if (auth.IsError)
        {
            return BuildAuthFailure(httpContext, auth.Errors);
        }

        var result = await fileHandler.HandleAsync(new GetOpdsDownloadFile.Request(key), cancellationToken);
        return result.Match<IResult>(
            static file => TypedResults.PhysicalFile(file.FullPath, file.ContentType, file.FileName, enableRangeProcessing: true),
            static errors => errors.ToProblem());
    }

    private static void ApplyOpdsSecurityHeaders(HttpContext httpContext)
    {
        httpContext.Response.Headers.CacheControl = "private, no-store";
        httpContext.Response.Headers.Pragma = "no-cache";
        httpContext.Response.Headers.Vary = HeaderNames.Authorization;
    }

    private static async Task<ErrorOr<UserSummary>> AuthenticateAsync(
        HttpContext httpContext,
        IHandler<AuthenticateOpdsUser.Request, AuthenticateOpdsUser.Response> authHandler,
        CancellationToken cancellationToken)
    {
        var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!TryReadBasicCredentials(httpContext, out var username, out var token))
        {
            return Error.Unauthorized("opds.missing_credentials", "OPDS Basic Auth credentials are required.");
        }

        var result = await authHandler.HandleAsync(new AuthenticateOpdsUser.Request(username, token, remoteIp), cancellationToken);
        return result.IsError ? result.Errors : result.Value.User;
    }

    private static ProblemHttpResult BuildAuthFailure(HttpContext httpContext, List<Error> errors)
    {
        var isRateLimited = errors.Count > 0 && errors[0].NumericType == StatusCodes.Status429TooManyRequests;
        if (!isRateLimited)
        {
            httpContext.Response.Headers[HeaderNames.WWWAuthenticate] = "Basic realm=\"Inkarr OPDS\", charset=\"UTF-8\"";
        }

        return errors.ToProblem();
    }

    private static bool TryReadBasicCredentials(HttpContext httpContext, out string username, out string token)
    {
        username = string.Empty;
        token = string.Empty;

        var rawHeader = httpContext.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(rawHeader)
            || !AuthenticationHeaderValue.TryParse(rawHeader, out var parsed)
            || !string.Equals(parsed.Scheme, "Basic", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(parsed.Parameter))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(parsed.Parameter));
            var colon = decoded.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                return false;
            }

            username = decoded[..colon];
            token = decoded[(colon + 1)..];
            return !string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(token);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
