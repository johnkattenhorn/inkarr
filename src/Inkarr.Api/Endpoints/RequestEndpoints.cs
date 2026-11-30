using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Requests;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class RequestEndpoints
{
    internal sealed record CreateRequestBody(string BookRef, EbookFormat PreferredFormat = EbookFormat.Epub);

    internal sealed record CreateManualRequestBody(
        string Title,
        string PrimaryAuthor,
        string? Isbn13,
        EbookFormat PreferredFormat = EbookFormat.Epub);

    internal sealed record GrabReleaseBody(
        string Protocol,
        string DownloadAddress,
        string ReleaseTitle);

    public static IEndpointRouteBuilder MapRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/requests")
            .WithTags("Requests")
            .AddEndpointFilter<RequireSignedInFilter>();

        group.MapGet("/", HandleListAsync)
            .WithName("ListBookRequests")
            .WithSummary("Lists book requests (all for managers, own requests for members).");

        group.MapPost("/", HandleCreateAsync)
            .WithName("CreateBookRequest")
            .WithSummary("Creates a new eBook request (auto-dispatches when auto-approved).");

        group.MapPost("/manual", HandleCreateManualAsync)
            .WithName("CreateManualBookRequest")
            .WithSummary("Creates a manual eBook request for a title absent from catalogs.");

        group.MapGet("/{id:guid}/releases", HandleSearchReleasesAsync)
            .AddEndpointFilter<RequireManageRequestsFilter>()
            .WithName("SearchRequestReleases")
            .WithSummary("Searches Prowlarr and Newznab for scored eBook releases matching a request.");

        group.MapPost("/{id:guid}/grab", HandleGrabReleaseAsync)
            .AddEndpointFilter<RequireManageRequestsFilter>()
            .WithName("GrabRelease")
            .WithSummary("Sends a selected release to an enabled Usenet or Torrent download client.");

        group.MapPost("/{id:guid}/approve", HandleApproveAsync)
            .AddEndpointFilter<RequireManageRequestsFilter>()
            .WithName("ApproveBookRequest")
            .WithSummary("Approves or retries a book request and dispatches it.");

        group.MapPost("/{id:guid}/decline", HandleDeclineAsync)
            .AddEndpointFilter<RequireManageRequestsFilter>()
            .WithName("DeclineBookRequest")
            .WithSummary("Declines a book request.");

        group.MapDelete("/{id:guid}", HandleDeleteAsync)
            .WithName("DeleteBookRequest")
            .WithSummary("Deletes a pending own request or any request as a manager.");

        group.MapGet("/{id:guid}/download", HandleDownloadAsync)
            .WithName("DownloadRequestBook")
            .WithSummary("Downloads the imported eBook file for an available request.");

        return app;
    }

    private static async Task<Results<Ok<ListBookRequests.Response>, ProblemHttpResult>> HandleListAsync(
        string? status,
        HttpContext httpContext,
        IHandler<ListBookRequests.Request, ListBookRequests.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new ListBookRequests.Request(actor, status), cancellationToken))
            .Match<Results<Ok<ListBookRequests.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Created<CreateBookRequest.Response>, ProblemHttpResult>> HandleCreateAsync(
        CreateRequestBody body,
        HttpContext httpContext,
        IHandler<CreateBookRequest.Request, CreateBookRequest.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!BookRef.TryFrom(body.BookRef, out var bookRef))
        {
            return TypedResults.Problem("Invalid book reference.", statusCode: StatusCodes.Status400BadRequest);
        }

        var req = new CreateBookRequest.Request(actor, bookRef, body.PreferredFormat);
        return (await handler.HandleAsync(req, cancellationToken))
            .Match<Results<Created<CreateBookRequest.Response>, ProblemHttpResult>>(
                static created => TypedResults.Created($"/api/requests/{created.Request.Id}", created),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Created<CreateManualBookRequest.Response>, ProblemHttpResult>> HandleCreateManualAsync(
        CreateManualRequestBody body,
        HttpContext httpContext,
        IHandler<CreateManualBookRequest.Request, CreateManualBookRequest.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        var req = new CreateManualBookRequest.Request(actor, body.Title, body.PrimaryAuthor, body.Isbn13, body.PreferredFormat);
        return (await handler.HandleAsync(req, cancellationToken))
            .Match<Results<Created<CreateManualBookRequest.Response>, ProblemHttpResult>>(
                static created => TypedResults.Created($"/api/requests/{created.Request.Id}", created),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<SearchRequestReleases.Response>, ProblemHttpResult>> HandleSearchReleasesAsync(
        Guid id,
        string? q,
        IHandler<SearchRequestReleases.Request, SearchRequestReleases.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!RequestId.TryFrom(id, out var requestId))
        {
            return TypedResults.Problem("Invalid request ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new SearchRequestReleases.Request(requestId, q), cancellationToken))
            .Match<Results<Ok<SearchRequestReleases.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<GrabRelease.Response>, ProblemHttpResult>> HandleGrabReleaseAsync(
        Guid id,
        GrabReleaseBody body,
        HttpContext httpContext,
        IHandler<GrabRelease.Request, GrabRelease.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!RequestId.TryFrom(id, out var requestId))
        {
            return TypedResults.Problem("Invalid request ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        var req = new GrabRelease.Request(requestId, actor, body.Protocol, body.DownloadAddress, body.ReleaseTitle);
        return (await handler.HandleAsync(req, cancellationToken))
            .Match<Results<Ok<GrabRelease.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<ApproveBookRequest.Response>, ProblemHttpResult>> HandleApproveAsync(
        Guid id,
        HttpContext httpContext,
        IHandler<ApproveBookRequest.Request, ApproveBookRequest.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!RequestId.TryFrom(id, out var requestId))
        {
            return TypedResults.Problem("Invalid request ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new ApproveBookRequest.Request(requestId, actor), cancellationToken))
            .Match<Results<Ok<ApproveBookRequest.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<DeclineBookRequest.Response>, ProblemHttpResult>> HandleDeclineAsync(
        Guid id,
        HttpContext httpContext,
        IHandler<DeclineBookRequest.Request, DeclineBookRequest.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!RequestId.TryFrom(id, out var requestId))
        {
            return TypedResults.Problem("Invalid request ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new DeclineBookRequest.Request(requestId, actor), cancellationToken))
            .Match<Results<Ok<DeclineBookRequest.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<DeleteBookRequest.Response>, ProblemHttpResult>> HandleDeleteAsync(
        Guid id,
        HttpContext httpContext,
        IHandler<DeleteBookRequest.Request, DeleteBookRequest.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!RequestId.TryFrom(id, out var requestId))
        {
            return TypedResults.Problem("Invalid request ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new DeleteBookRequest.Request(requestId, actor), cancellationToken))
            .Match<Results<Ok<DeleteBookRequest.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<PhysicalFileHttpResult, ProblemHttpResult>> HandleDownloadAsync(
        Guid id,
        IHandler<GetRequestDownloadFile.Request, GetRequestDownloadFile.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!RequestId.TryFrom(id, out var requestId))
        {
            return TypedResults.Problem("Invalid request ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new GetRequestDownloadFile.Request(requestId), cancellationToken))
            .Match<Results<PhysicalFileHttpResult, ProblemHttpResult>>(
                static file => TypedResults.PhysicalFile(file.FullPath, file.ContentType, file.FileName, enableRangeProcessing: true),
                static errors => errors.ToProblem());
    }
}
