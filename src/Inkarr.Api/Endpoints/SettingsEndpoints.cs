using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Settings;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class SettingsEndpoints
{
    public static IEndpointRouteBuilder MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/settings")
            .WithTags("Settings")
            .AddEndpointFilter<RequireAdminFilter>();

        group.MapGet("/oidc", async Task<Results<Ok<GetOidcSettings.Response>, ProblemHttpResult>> (
                IHandler<GetOidcSettings.Request, GetOidcSettings.Response> handler,
                CancellationToken cancellationToken) =>
            (await handler.HandleAsync(new GetOidcSettings.Request(), cancellationToken))
                .Match<Results<Ok<GetOidcSettings.Response>, ProblemHttpResult>>(
                    static ok => TypedResults.Ok(ok),
                    static errors => errors.ToProblem()))
            .WithName("GetOidcSettings")
            .WithSummary("Returns OIDC SSO settings with secrets masked.");

        group.MapPut("/oidc", async Task<Results<Ok<UpdateOidcSettings.Response>, ProblemHttpResult>> (
                UpdateOidcSettings.Request body,
                IHandler<UpdateOidcSettings.Request, UpdateOidcSettings.Response> handler,
                CancellationToken cancellationToken) =>
            (await handler.HandleAsync(body, cancellationToken))
                .Match<Results<Ok<UpdateOidcSettings.Response>, ProblemHttpResult>>(
                    static ok => TypedResults.Ok(ok),
                    static errors => errors.ToProblem()))
            .WithName("UpdateOidcSettings")
            .WithSummary("Updates OIDC SSO settings and encrypts any provided client secret.");

        group.MapPost("/oidc/test", async Task<Results<Ok<TestOidcSettings.Response>, ProblemHttpResult>> (
                TestOidcSettings.Request body,
                IHandler<TestOidcSettings.Request, TestOidcSettings.Response> handler,
                CancellationToken cancellationToken) =>
            (await handler.HandleAsync(body, cancellationToken))
                .Match<Results<Ok<TestOidcSettings.Response>, ProblemHttpResult>>(
                    static ok => TypedResults.Ok(ok),
                    static errors => errors.ToProblem()))
            .WithName("TestOidcSettings")
            .WithSummary("Tests OIDC discovery and JWKS reachability.");

        return app;
    }
}
