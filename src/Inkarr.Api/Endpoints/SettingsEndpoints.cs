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

        group.MapGet("/oidc", HandleGetOidcAsync)
            .WithName("GetOidcSettings")
            .WithSummary("Returns OIDC SSO settings with secrets masked.");

        group.MapPut("/oidc", HandleUpdateOidcAsync)
            .WithName("UpdateOidcSettings")
            .WithSummary("Updates OIDC SSO settings and encrypts any provided client secret.");

        group.MapPost("/oidc/test", HandleTestOidcAsync)
            .WithName("TestOidcSettings")
            .WithSummary("Tests OIDC discovery and JWKS reachability.");

        group.MapGet("/catalog", HandleGetCatalogAsync)
            .WithName("GetCatalogSettings")
            .WithSummary("Returns catalog provider and Discover settings with secrets masked.");

        group.MapPut("/catalog", HandleUpdateCatalogAsync)
            .WithName("UpdateCatalogSettings")
            .WithSummary("Updates Hardcover/Google Books credentials and Discover preferences.");

        group.MapPost("/catalog/hardcover/test", HandleTestHardcoverAsync)
            .WithName("TestHardcoverConnection")
            .WithSummary("Verifies a Hardcover API token against the live GraphQL endpoint.");

        return app;
    }

    private static async Task<Results<Ok<GetOidcSettings.Response>, ProblemHttpResult>> HandleGetOidcAsync(
        IHandler<GetOidcSettings.Request, GetOidcSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetOidcSettings.Request(), cancellationToken))
            .Match<Results<Ok<GetOidcSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateOidcSettings.Response>, ProblemHttpResult>> HandleUpdateOidcAsync(
        UpdateOidcSettings.Request body,
        IHandler<UpdateOidcSettings.Request, UpdateOidcSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateOidcSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestOidcSettings.Response>, ProblemHttpResult>> HandleTestOidcAsync(
        TestOidcSettings.Request body,
        IHandler<TestOidcSettings.Request, TestOidcSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestOidcSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<GetCatalogSettings.Response>, ProblemHttpResult>> HandleGetCatalogAsync(
        IHandler<GetCatalogSettings.Request, GetCatalogSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetCatalogSettings.Request(), cancellationToken))
            .Match<Results<Ok<GetCatalogSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateCatalogSettings.Response>, ProblemHttpResult>> HandleUpdateCatalogAsync(
        UpdateCatalogSettings.Request body,
        IHandler<UpdateCatalogSettings.Request, UpdateCatalogSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateCatalogSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestHardcoverConnection.Response>, ProblemHttpResult>> HandleTestHardcoverAsync(
        TestHardcoverConnection.Request body,
        IHandler<TestHardcoverConnection.Request, TestHardcoverConnection.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestHardcoverConnection.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
}
