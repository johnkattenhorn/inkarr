using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Invites;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class InviteEndpoints
{
    internal sealed record CreateInviteBody(string? Label, int ExpiresInDays, int? MaxUses);
    internal sealed record RedeemInviteBody(string Username, string? Email, string Password);

    public static IEndpointRouteBuilder MapInviteEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/invites")
            .WithTags("Invites")
            .AddEndpointFilter<RequireAdminFilter>();

        admin.MapGet("/", async Task<Results<Ok<ListInvites.Response>, ProblemHttpResult>> (
                IHandler<ListInvites.Request, ListInvites.Response> handler,
                CancellationToken cancellationToken) =>
            (await handler.HandleAsync(new ListInvites.Request(), cancellationToken))
                .Match<Results<Ok<ListInvites.Response>, ProblemHttpResult>>(
                    static ok => TypedResults.Ok(ok),
                    static errors => errors.ToProblem()))
            .WithName("ListInvites")
            .WithSummary("Lists invite links and usage counts.");

        admin.MapPost("/", HandleCreateInviteAsync)
            .WithName("CreateInvite")
            .WithSummary("Creates a new invite link and returns its one-time token.");

        admin.MapDelete("/{id:guid}", HandleRevokeInviteAsync)
            .WithName("RevokeInvite")
            .WithSummary("Revokes an active invite link.");

        var pub = app.MapGroup("/api/invites/public").WithTags("Invites");

        pub.MapGet("/{token}", async Task<Results<Ok<GetInviteInfo.Response>, ProblemHttpResult>> (
                string token,
                IHandler<GetInviteInfo.Request, GetInviteInfo.Response> handler,
                CancellationToken cancellationToken) =>
            (await handler.HandleAsync(new GetInviteInfo.Request(token), cancellationToken))
                .Match<Results<Ok<GetInviteInfo.Response>, ProblemHttpResult>>(
                    static ok => TypedResults.Ok(ok),
                    static errors => errors.ToProblem()))
            .WithName("GetInviteInfo")
            .WithSummary("Checks whether a public invite token is valid.");

        pub.MapPost("/{token}/redeem", HandleRedeemInviteAsync)
            .WithName("RedeemInvite")
            .WithSummary("Redeems an invite link to create a user account and sign in.");

        return app;
    }

    private static async Task<Results<Created<CreateInvite.Response>, ProblemHttpResult>> HandleCreateInviteAsync(
        CreateInviteBody body,
        HttpContext httpContext,
        IHandler<CreateInvite.Request, CreateInvite.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        var req = new CreateInvite.Request(actor.Id, body.Label, body.ExpiresInDays, body.MaxUses);
        return (await handler.HandleAsync(req, cancellationToken))
            .Match<Results<Created<CreateInvite.Response>, ProblemHttpResult>>(
                static created => TypedResults.Created($"/api/invites/{created.Id}", created),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<RevokeInvite.Response>, ProblemHttpResult>> HandleRevokeInviteAsync(
        Guid id,
        IHandler<RevokeInvite.Request, RevokeInvite.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!InviteId.TryFrom(id, out var inviteId))
        {
            return TypedResults.Problem("Invalid invite ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new RevokeInvite.Request(inviteId), cancellationToken))
            .Match<Results<Ok<RevokeInvite.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<AuthEndpoints.AuthUserResponse>, ProblemHttpResult>> HandleRedeemInviteAsync(
        string token,
        RedeemInviteBody body,
        HttpContext httpContext,
        IHandler<RedeemInvite.Request, RedeemInvite.Response> handler,
        CancellationToken cancellationToken)
    {
        var req = new RedeemInvite.Request(
            token,
            body.Username,
            body.Email,
            body.Password,
            SessionCookieHelper.GetClientIp(httpContext));

        var result = await handler.HandleAsync(req, cancellationToken);
        if (result.IsError)
        {
            return result.Errors.ToProblem();
        }

        SessionCookieHelper.WriteSessionCookie(httpContext, result.Value.SessionToken);
        return TypedResults.Ok(new AuthEndpoints.AuthUserResponse(result.Value.User));
    }
}
