using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Books;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Catalog;
using Inkarr.Features.Delivery;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class CatalogEndpoints
{
    internal sealed record RequestAudiobookBody(string Asin);

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/catalog")
            .WithTags("Catalog")
            .AddEndpointFilter<RequireSignedInFilter>();

        group.MapGet("/discover", HandleDiscoverAsync)
            .WithName("GetDiscoverRows")
            .WithSummary("Returns Popular, New Releases, and configured Genre rows.");

        group.MapGet("/search", HandleSearchAsync)
            .WithName("SearchBooks")
            .WithSummary("Searches eBooks across Hardcover, Open Library, and Google Books.");

        group.MapGet("/list", HandleListByAsync)
            .WithName("ListBooksBy")
            .WithSummary("Lists books by popular, new, genre, author, or series.");

        group.MapGet("/books/{bookRef}", HandleGetBookAsync)
            .WithName("GetBookDetail")
            .WithSummary("Returns full details for a single catalog book.");

        group.MapGet("/books/{bookRef}/download", HandleDownloadBookAsync)
            .WithName("DownloadCatalogBook")
            .WithSummary("Downloads the local eBook file for any available library book.");

        group.MapPost("/books/{bookRef}/send-to-kindle", HandleSendToKindleAsync)
            .WithName("SendBookToKindle")
            .WithSummary("Emails a Kindle-compatible (EPUB/PDF) library book to the user's configured Kindle address.");

        group.MapGet("/books/{bookRef}/audiobook", HandleGetBookAudiobookAsync)
            .WithName("GetBookAudiobookStatus")
            .WithSummary("Checks companion Spokarr for audiobook availability and request status.");

        group.MapPost("/books/{bookRef}/audiobook/request", HandleRequestBookAudiobookAsync)
            .WithName("RequestBookAudiobook")
            .WithSummary("Submits an audiobook request to companion Spokarr for a matched ASIN.");

        return app;
    }

    private static async Task<Results<Ok<GetDiscoverRows.Response>, ProblemHttpResult>> HandleDiscoverAsync(
        IHandler<GetDiscoverRows.Request, GetDiscoverRows.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new GetDiscoverRows.Request(), cancellationToken))
            .Match<Results<Ok<GetDiscoverRows.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<SearchBooks.Response>, ProblemHttpResult>> HandleSearchAsync(
        string? q,
        string? genre,
        int? limit,
        IHandler<SearchBooks.Request, SearchBooks.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new SearchBooks.Request(q ?? string.Empty, genre, limit ?? 30), cancellationToken))
            .Match<Results<Ok<SearchBooks.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<ListBooksBy.Response>, ProblemHttpResult>> HandleListByAsync(
        string kind,
        string? name,
        int? limit,
        IHandler<ListBooksBy.Request, ListBooksBy.Response> handler,
        CancellationToken cancellationToken) =>
        (await handler.HandleAsync(new ListBooksBy.Request(kind, name ?? string.Empty, limit ?? 40), cancellationToken))
            .Match<Results<Ok<ListBooksBy.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());

    private static async Task<Results<Ok<GetBookDetail.Response>, ProblemHttpResult>> HandleGetBookAsync(
        string bookRef,
        IHandler<GetBookDetail.Request, GetBookDetail.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!BookRef.TryFrom(bookRef, out var parsed))
        {
            return TypedResults.Problem("Invalid book reference.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new GetBookDetail.Request(parsed), cancellationToken))
            .Match<Results<Ok<GetBookDetail.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<PhysicalFileHttpResult, ProblemHttpResult>> HandleDownloadBookAsync(
        string bookRef,
        IHandler<GetBookDownloadFile.Request, GetBookDownloadFile.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!BookRef.TryFrom(bookRef, out var parsed))
        {
            return TypedResults.Problem("Invalid book reference.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new GetBookDownloadFile.Request(parsed), cancellationToken))
            .Match<Results<PhysicalFileHttpResult, ProblemHttpResult>>(
                static file => TypedResults.PhysicalFile(file.FullPath, file.ContentType, file.FileName, enableRangeProcessing: true),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<SendBookToKindle.Response>, ProblemHttpResult>> HandleSendToKindleAsync(
        string bookRef,
        HttpContext httpContext,
        IHandler<SendBookToKindle.Request, SendBookToKindle.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!BookRef.TryFrom(bookRef, out var parsed))
        {
            return TypedResults.Problem("Invalid book reference.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new SendBookToKindle.Request(actor, parsed), cancellationToken))
            .Match<Results<Ok<SendBookToKindle.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<GetBookAudiobookStatus.Response>, ProblemHttpResult>> HandleGetBookAudiobookAsync(
        string bookRef,
        HttpContext httpContext,
        IHandler<GetBookAudiobookStatus.Request, GetBookAudiobookStatus.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!BookRef.TryFrom(bookRef, out var parsed))
        {
            return TypedResults.Problem("Invalid book reference.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new GetBookAudiobookStatus.Request(actor, parsed), cancellationToken))
            .Match<Results<Ok<GetBookAudiobookStatus.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<RequestBookAudiobook.Response>, ProblemHttpResult>> HandleRequestBookAudiobookAsync(
        string bookRef,
        RequestAudiobookBody body,
        HttpContext httpContext,
        IHandler<RequestBookAudiobook.Request, RequestBookAudiobook.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!BookRef.TryFrom(bookRef, out var parsed))
        {
            return TypedResults.Problem("Invalid book reference.", statusCode: StatusCodes.Status400BadRequest);
        }

        return (await handler.HandleAsync(new RequestBookAudiobook.Request(actor, parsed, body.Asin), cancellationToken))
            .Match<Results<Ok<RequestBookAudiobook.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }
}
