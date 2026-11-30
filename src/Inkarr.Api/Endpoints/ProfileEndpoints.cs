using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Books;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Profile;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class ProfileEndpoints
{
    internal sealed record UpdateProfileBody(
        EbookFormat PreferredFormat,
        string? KindleEmail = null,
        bool AutoSendToKindle = false,
        bool UpdateKindleSettings = false);

    public static IEndpointRouteBuilder MapProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/profile")
            .WithTags("Profile")
            .AddEndpointFilter<RequireSignedInFilter>();

        group.MapGet("/", HandleGetProfileAsync)
            .WithName("GetMyReaderProfile")
            .WithSummary("Returns the signed-in user's reader preferences and OPDS token status.");

        group.MapPut("/", HandleUpdateProfileAsync)
            .WithName("UpdateMyReaderProfile")
            .WithSummary("Updates the signed-in user's reader preferences.");

        group.MapPost("/opds/rotate", HandleRotateOpdsAsync)
            .WithName("RotateOpdsToken")
            .WithSummary("Generates or rotates the signed-in user's OPDS feed token (returned once).");

        group.MapDelete("/opds", HandleRevokeOpdsAsync)
            .WithName("RevokeOpdsToken")
            .WithSummary("Revokes the signed-in user's OPDS feed token immediately.");

        return app;
    }

    private static async Task<Results<Ok<GetMyReaderProfile.Response>, ProblemHttpResult>> HandleGetProfileAsync(
        HttpContext httpContext,
        IHandler<GetMyReaderProfile.Request, GetMyReaderProfile.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new GetMyReaderProfile.Request(actor.Id), cancellationToken))
            .Match<Results<Ok<GetMyReaderProfile.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<UpdateMyReaderProfile.Response>, ProblemHttpResult>> HandleUpdateProfileAsync(
        UpdateProfileBody body,
        HttpContext httpContext,
        IHandler<UpdateMyReaderProfile.Request, UpdateMyReaderProfile.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        var req = new UpdateMyReaderProfile.Request(
            actor.Id,
            body.PreferredFormat,
            body.KindleEmail,
            body.AutoSendToKindle,
            body.UpdateKindleSettings);
        return (await handler.HandleAsync(req, cancellationToken))
            .Match<Results<Ok<UpdateMyReaderProfile.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<RotateOpdsToken.Response>, ProblemHttpResult>> HandleRotateOpdsAsync(
        HttpContext httpContext,
        IHandler<RotateOpdsToken.Request, RotateOpdsToken.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new RotateOpdsToken.Request(actor.Id), cancellationToken))
            .Match<Results<Ok<RotateOpdsToken.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<RevokeOpdsToken.Response>, ProblemHttpResult>> HandleRevokeOpdsAsync(
        HttpContext httpContext,
        IHandler<RevokeOpdsToken.Request, RevokeOpdsToken.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new RevokeOpdsToken.Request(actor.Id), cancellationToken))
            .Match<Results<Ok<RevokeOpdsToken.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }
}
