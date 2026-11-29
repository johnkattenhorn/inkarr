using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Settings;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class IntegrationSettingsEndpoints
{
    public static IEndpointRouteBuilder MapIntegrationSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/settings")
            .WithTags("Settings")
            .AddEndpointFilter<RequireAdminFilter>();

        group.MapGet("/chaptarr", HandleGetChaptarrAsync)
            .WithName("GetChaptarrSettings")
            .WithSummary("Returns Chaptarr eBook backend settings with API key masked.");

        group.MapPut("/chaptarr", HandleUpdateChaptarrAsync)
            .WithName("UpdateChaptarrSettings")
            .WithSummary("Updates Chaptarr eBook backend settings.");

        group.MapPost("/chaptarr/test", HandleTestChaptarrAsync)
            .WithName("TestChaptarrConnection")
            .WithSummary("Tests Chaptarr connectivity and returns eBook root folders and profiles.");

        group.MapGet("/library", HandleGetLibraryAsync)
            .WithName("GetLibrarySettings")
            .WithSummary("Returns eBook library adapter settings (BookLore, Audiobookshelf, LocalFolder).");

        group.MapPut("/library", HandleUpdateLibraryAsync)
            .WithName("UpdateLibrarySettings")
            .WithSummary("Updates eBook library adapter settings.");

        group.MapPost("/library/test", HandleTestLibraryAsync)
            .WithName("TestLibraryConnection")
            .WithSummary("Tests connectivity to the selected eBook library provider.");

        return app;
    }

    private static async Task<Results<Ok<GetChaptarrSettings.Response>, ProblemHttpResult>> HandleGetChaptarrAsync(
        IHandler<GetChaptarrSettings.Request, GetChaptarrSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetChaptarrSettings.Request(), cancellationToken))
            .Match<Results<Ok<GetChaptarrSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateChaptarrSettings.Response>, ProblemHttpResult>> HandleUpdateChaptarrAsync(
        UpdateChaptarrSettings.Request body,
        IHandler<UpdateChaptarrSettings.Request, UpdateChaptarrSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateChaptarrSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestChaptarrConnection.Response>, ProblemHttpResult>> HandleTestChaptarrAsync(
        TestChaptarrConnection.Request body,
        IHandler<TestChaptarrConnection.Request, TestChaptarrConnection.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestChaptarrConnection.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<GetLibrarySettings.Response>, ProblemHttpResult>> HandleGetLibraryAsync(
        IHandler<GetLibrarySettings.Request, GetLibrarySettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetLibrarySettings.Request(), cancellationToken))
            .Match<Results<Ok<GetLibrarySettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateLibrarySettings.Response>, ProblemHttpResult>> HandleUpdateLibraryAsync(
        UpdateLibrarySettings.Request body,
        IHandler<UpdateLibrarySettings.Request, UpdateLibrarySettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateLibrarySettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestLibraryConnection.Response>, ProblemHttpResult>> HandleTestLibraryAsync(
        TestLibraryConnection.Request body,
        IHandler<TestLibraryConnection.Request, TestLibraryConnection.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestLibraryConnection.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
}
