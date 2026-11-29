using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Follows;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Follows;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class FollowEndpoints
{
    internal sealed record CreateFollowBody(string Kind, string TargetName, bool AutoRequest = true);

    public static IEndpointRouteBuilder MapFollowEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/follows")
            .WithTags("Follows")
            .AddEndpointFilter<RequireSignedInFilter>();

        group.MapGet("/", HandleListAsync)
            .WithName("ListFollows")
            .WithSummary("Lists the signed-in user's followed authors and series.");

        group.MapPost("/", HandleCreateAsync)
            .WithName("CreateFollow")
            .WithSummary("Follows an author or series and seeds currently known books.");

        group.MapDelete("/{id:guid}", HandleDeleteAsync)
            .WithName("DeleteFollow")
            .WithSummary("Removes a followed author or series.");

        group.MapPost("/check", HandleCheckNowAsync)
            .WithName("CheckFollows")
            .WithSummary("Checks the user's followed authors and series for new releases now.");

        return app;
    }

    private static async Task<Results<Ok<ListFollows.Response>, ProblemHttpResult>> HandleListAsync(
        HttpContext httpContext,
        IHandler<ListFollows.Request, ListFollows.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new ListFollows.Request(actor.Id), cancellationToken))
            .Match<Results<Ok<ListFollows.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Created<CreateFollow.Response>, ProblemHttpResult>> HandleCreateAsync(
        CreateFollowBody body,
        HttpContext httpContext,
        IHandler<CreateFollow.Request, CreateFollow.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new CreateFollow.Request(actor, body.Kind, body.TargetName, body.AutoRequest), cancellationToken))
            .Match<Results<Created<CreateFollow.Response>, ProblemHttpResult>>(
                static created => TypedResults.Created($"/api/follows/{created.Follow.Id}", created),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<DeleteFollow.Response>, ProblemHttpResult>> HandleDeleteAsync(
        Guid id,
        HttpContext httpContext,
        IHandler<DeleteFollow.Request, DeleteFollow.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!FollowId.TryFrom(id, out var followId))
        {
            return TypedResults.Problem("Invalid follow ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new DeleteFollow.Request(followId, actor), cancellationToken))
            .Match<Results<Ok<DeleteFollow.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<CheckFollows.Response>, ProblemHttpResult>> HandleCheckNowAsync(
        HttpContext httpContext,
        IHandler<CheckFollows.Request, CheckFollows.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new CheckFollows.Request(actor.Id), cancellationToken))
            .Match<Results<Ok<CheckFollows.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }
}
