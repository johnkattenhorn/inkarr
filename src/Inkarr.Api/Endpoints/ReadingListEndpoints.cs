using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Books;
using Inkarr.Domain.ReadingLists;
using Inkarr.Features.Abstractions;
using Inkarr.Features.ReadingLists;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class ReadingListEndpoints
{
    internal sealed record ImportGoodreadsBody(string CsvContent, bool ToReadOnly = true);

    internal sealed record SyncHardcoverBody(string? PersonalTokenOverride = null);

    internal sealed record RequestEntryBody(EbookFormat PreferredFormat = EbookFormat.Epub);

    public static IEndpointRouteBuilder MapReadingListEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reading-list")
            .WithTags("ReadingList")
            .AddEndpointFilter<RequireSignedInFilter>();

        group.MapGet("/", HandleListAsync)
            .WithName("ListReadingList")
            .WithSummary("Lists the signed-in user's synced Hardcover and Goodreads reading list entries.");

        group.MapPost("/goodreads", HandleImportGoodreadsAsync)
            .WithName("ImportGoodreadsCsv")
            .WithSummary("Imports books from a Goodreads library export CSV (up to 2 MB).");

        group.MapPost("/hardcover/sync", HandleSyncHardcoverAsync)
            .WithName("SyncHardcoverWantToRead")
            .WithSummary("Syncs the signed-in user's Hardcover Want-to-Read list.");

        group.MapPost("/{id:guid}/request", HandleRequestEntryAsync)
            .WithName("RequestReadingListEntry")
            .WithSummary("Creates an eBook request from a reading list entry.");

        group.MapDelete("/{id:guid}", HandleDeleteEntryAsync)
            .WithName("DeleteReadingListEntry")
            .WithSummary("Deletes a reading list entry.");

        return app;
    }

    private static async Task<Results<Ok<ListReadingList.Response>, ProblemHttpResult>> HandleListAsync(
        HttpContext httpContext,
        IHandler<ListReadingList.Request, ListReadingList.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new ListReadingList.Request(actor.Id), cancellationToken))
            .Match<Results<Ok<ListReadingList.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<ImportGoodreadsCsv.Response>, ProblemHttpResult>> HandleImportGoodreadsAsync(
        ImportGoodreadsBody body,
        HttpContext httpContext,
        IHandler<ImportGoodreadsCsv.Request, ImportGoodreadsCsv.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new ImportGoodreadsCsv.Request(actor, body.CsvContent, body.ToReadOnly), cancellationToken))
            .Match<Results<Ok<ImportGoodreadsCsv.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<SyncHardcoverWantToRead.Response>, ProblemHttpResult>> HandleSyncHardcoverAsync(
        SyncHardcoverBody body,
        HttpContext httpContext,
        IHandler<SyncHardcoverWantToRead.Request, SyncHardcoverWantToRead.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new SyncHardcoverWantToRead.Request(actor, body.PersonalTokenOverride), cancellationToken))
            .Match<Results<Ok<SyncHardcoverWantToRead.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Created<RequestReadingListEntry.Response>, ProblemHttpResult>> HandleRequestEntryAsync(
        Guid id,
        RequestEntryBody body,
        HttpContext httpContext,
        IHandler<RequestReadingListEntry.Request, RequestReadingListEntry.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!ReadingListEntryId.TryFrom(id, out var entryId))
        {
            return TypedResults.Problem("Invalid reading list entry ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new RequestReadingListEntry.Request(entryId, actor, body.PreferredFormat), cancellationToken))
            .Match<Results<Created<RequestReadingListEntry.Response>, ProblemHttpResult>>(
                static created => TypedResults.Created($"/api/requests/{created.Request.Id}", created),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<DeleteReadingListEntry.Response>, ProblemHttpResult>> HandleDeleteEntryAsync(
        Guid id,
        HttpContext httpContext,
        IHandler<DeleteReadingListEntry.Request, DeleteReadingListEntry.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!ReadingListEntryId.TryFrom(id, out var entryId))
        {
            return TypedResults.Problem("Invalid reading list entry ID.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new DeleteReadingListEntry.Request(entryId, actor), cancellationToken))
            .Match<Results<Ok<DeleteReadingListEntry.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }
}
