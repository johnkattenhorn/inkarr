using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Users;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class UserEndpoints
{
    internal sealed record UpdateAccessBody(
        UserRole Role,
        bool CanRequest,
        bool AutoApprove,
        bool ManageRequests,
        bool IsDisabled);

    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users")
            .WithTags("Users")
            .AddEndpointFilter<RequireAdminFilter>();

        group.MapGet("/", HandleListUsersAsync)
            .WithName("ListUsers")
            .WithSummary("Lists all household users and their request counts.");

        group.MapPut("/{id:guid}", HandleUpdateAccessAsync)
            .WithName("UpdateUserAccess")
            .WithSummary("Updates a user's role, permissions, or disabled state.");

        group.MapDelete("/{id:guid}", HandleDeleteUserAsync)
            .WithName("DeleteUser")
            .WithSummary("Deletes a non-owner user account and revokes its sessions.");

        return app;
    }

    private static async Task<Results<Ok<ListUsers.Response>, ProblemHttpResult>> HandleListUsersAsync(
        IHandler<ListUsers.Request, ListUsers.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new ListUsers.Request(), cancellationToken))
            .Match<Results<Ok<ListUsers.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateUserAccess.Response>, ProblemHttpResult>> HandleUpdateAccessAsync(
        Guid id,
        UpdateAccessBody body,
        IHandler<UpdateUserAccess.Request, UpdateUserAccess.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!UserId.TryFrom(id, out var userId))
        {
            return TypedResults.Problem("Invalid user ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        var req = new UpdateUserAccess.Request(
            userId,
            body.Role,
            body.CanRequest,
            body.AutoApprove,
            body.ManageRequests,
            body.IsDisabled);
        return (await handler.HandleAsync(req, cancellationToken))
            .Match<Results<Ok<UpdateUserAccess.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<DeleteUser.Response>, ProblemHttpResult>> HandleDeleteUserAsync(
        Guid id,
        HttpContext httpContext,
        IHandler<DeleteUser.Request, DeleteUser.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!UserId.TryFrom(id, out var userId))
        {
            return TypedResults.Problem("Invalid user ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new DeleteUser.Request(userId, actor.Id), cancellationToken))
            .Match<Results<Ok<DeleteUser.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }
}
