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
            .WithSummary("Returns eBook library adapter settings (BookLore, Audiobookshelf, Kavita, Komga, CalibreWeb, LocalFolder).");

        group.MapPut("/library", HandleUpdateLibraryAsync)
            .WithName("UpdateLibrarySettings")
            .WithSummary("Updates eBook library adapter settings.");

        group.MapPost("/library/test", HandleTestLibraryAsync)
            .WithName("TestLibraryConnection")
            .WithSummary("Tests connectivity to the selected eBook library provider.");

        group.MapGet("/indexers", HandleGetIndexersAsync)
            .WithName("GetIndexerSettings")
            .WithSummary("Returns Prowlarr and Newznab indexer settings with API keys masked.");

        group.MapPut("/indexers", HandleUpdateIndexersAsync)
            .WithName("UpdateIndexerSettings")
            .WithSummary("Updates Prowlarr and Newznab indexer settings.");

        group.MapPost("/indexers/test", HandleTestIndexerAsync)
            .WithName("TestIndexerConnection")
            .WithSummary("Tests connectivity to Prowlarr or a Newznab indexer.");

        group.MapGet("/downloads", HandleGetDownloadClientsAsync)
            .WithName("GetDownloadClientSettings")
            .WithSummary("Returns SABnzbd, qBittorrent, NZBGet, Transmission, and Deluge settings with secrets masked.");

        group.MapPut("/downloads", HandleUpdateDownloadClientAsync)
            .WithName("UpdateDownloadClientSettings")
            .WithSummary("Updates a single download client configuration.");

        group.MapPost("/downloads/test", HandleTestDownloadClientAsync)
            .WithName("TestDownloadClientConnection")
            .WithSummary("Tests connectivity to a configured download client.");

        MapNotificationAndLogRoutes(group);
        return app;
    }

    private static void MapNotificationAndLogRoutes(RouteGroupBuilder group)
    {
        group.MapGet("/notifications", HandleGetNotificationsAsync)
            .WithName("GetNotificationSettings")
            .WithSummary("Returns Discord and ntfy notification settings with secrets masked.");

        group.MapPut("/notifications", HandleUpdateNotificationsAsync)
            .WithName("UpdateNotificationSettings")
            .WithSummary("Updates Discord and ntfy notification settings.");

        group.MapPost("/notifications/test", HandleTestNotificationAsync)
            .WithName("TestNotificationChannel")
            .WithSummary("Sends a test alert to Discord or ntfy.");

        group.MapGet("/logs", HandleGetLogsAsync)
            .WithName("GetRecentLogs")
            .WithSummary("Returns recent application logs with secrets redacted.");

        group.MapGet("/spokarr", HandleGetSpokarrAsync)
            .WithName("GetSpokarrSettings")
            .WithSummary("Returns Spokarr audiobook companion settings with password masked.");

        group.MapPut("/spokarr", HandleUpdateSpokarrAsync)
            .WithName("UpdateSpokarrSettings")
            .WithSummary("Updates Spokarr audiobook companion settings.");

        group.MapPost("/spokarr/test", HandleTestSpokarrAsync)
            .WithName("TestSpokarrConnection")
            .WithSummary("Tests Spokarr connectivity and companion authentication.");

        group.MapGet("/smtp", HandleGetSmtpAsync)
            .WithName("GetSmtpSettings")
            .WithSummary("Returns SMTP delivery settings with password masked.");

        group.MapPut("/smtp", HandleUpdateSmtpAsync)
            .WithName("UpdateSmtpSettings")
            .WithSummary("Updates SMTP delivery settings.");

        group.MapPost("/smtp/test", HandleTestSmtpAsync)
            .WithName("TestSmtpSettings")
            .WithSummary("Sends a test email using the supplied or stored SMTP configuration.");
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

    private static async Task<Results<Ok<GetIndexerSettings.Response>, ProblemHttpResult>> HandleGetIndexersAsync(
        IHandler<GetIndexerSettings.Request, GetIndexerSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetIndexerSettings.Request(), cancellationToken))
            .Match<Results<Ok<GetIndexerSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateIndexerSettings.Response>, ProblemHttpResult>> HandleUpdateIndexersAsync(
        UpdateIndexerSettings.Request body,
        IHandler<UpdateIndexerSettings.Request, UpdateIndexerSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateIndexerSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestIndexerConnection.Response>, ProblemHttpResult>> HandleTestIndexerAsync(
        TestIndexerConnection.Request body,
        IHandler<TestIndexerConnection.Request, TestIndexerConnection.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestIndexerConnection.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<GetDownloadClientSettings.Response>, ProblemHttpResult>> HandleGetDownloadClientsAsync(
        IHandler<GetDownloadClientSettings.Request, GetDownloadClientSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetDownloadClientSettings.Request(), cancellationToken))
            .Match<Results<Ok<GetDownloadClientSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateDownloadClientSettings.Response>, ProblemHttpResult>> HandleUpdateDownloadClientAsync(
        UpdateDownloadClientSettings.Request body,
        IHandler<UpdateDownloadClientSettings.Request, UpdateDownloadClientSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateDownloadClientSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestDownloadClientConnection.Response>, ProblemHttpResult>> HandleTestDownloadClientAsync(
        TestDownloadClientConnection.Request body,
        IHandler<TestDownloadClientConnection.Request, TestDownloadClientConnection.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestDownloadClientConnection.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<GetNotificationSettings.Response>, ProblemHttpResult>> HandleGetNotificationsAsync(
        IHandler<GetNotificationSettings.Request, GetNotificationSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetNotificationSettings.Request(), cancellationToken))
            .Match<Results<Ok<GetNotificationSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateNotificationSettings.Response>, ProblemHttpResult>> HandleUpdateNotificationsAsync(
        UpdateNotificationSettings.Request body,
        IHandler<UpdateNotificationSettings.Request, UpdateNotificationSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateNotificationSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestNotificationChannel.Response>, ProblemHttpResult>> HandleTestNotificationAsync(
        TestNotificationChannel.Request body,
        IHandler<TestNotificationChannel.Request, TestNotificationChannel.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestNotificationChannel.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<GetRecentLogs.Response>, ProblemHttpResult>> HandleGetLogsAsync(
        string? level,
        int? limit,
        IHandler<GetRecentLogs.Request, GetRecentLogs.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetRecentLogs.Request(level, limit ?? 200), cancellationToken))
            .Match<Results<Ok<GetRecentLogs.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<GetSpokarrSettings.Response>, ProblemHttpResult>> HandleGetSpokarrAsync(
        IHandler<GetSpokarrSettings.Request, GetSpokarrSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetSpokarrSettings.Request(), cancellationToken))
            .Match<Results<Ok<GetSpokarrSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateSpokarrSettings.Response>, ProblemHttpResult>> HandleUpdateSpokarrAsync(
        UpdateSpokarrSettings.Request body,
        IHandler<UpdateSpokarrSettings.Request, UpdateSpokarrSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateSpokarrSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestSpokarrConnection.Response>, ProblemHttpResult>> HandleTestSpokarrAsync(
        TestSpokarrConnection.Request body,
        IHandler<TestSpokarrConnection.Request, TestSpokarrConnection.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestSpokarrConnection.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<GetSmtpSettings.Response>, ProblemHttpResult>> HandleGetSmtpAsync(
        IHandler<GetSmtpSettings.Request, GetSmtpSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetSmtpSettings.Request(), cancellationToken))
            .Match<Results<Ok<GetSmtpSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<UpdateSmtpSettings.Response>, ProblemHttpResult>> HandleUpdateSmtpAsync(
        UpdateSmtpSettings.Request body,
        IHandler<UpdateSmtpSettings.Request, UpdateSmtpSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<UpdateSmtpSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<TestSmtpSettings.Response>, ProblemHttpResult>> HandleTestSmtpAsync(
        TestSmtpSettings.Request body,
        IHandler<TestSmtpSettings.Request, TestSmtpSettings.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(body, cancellationToken))
            .Match<Results<Ok<TestSmtpSettings.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
}
