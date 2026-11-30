using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Books;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Reader;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;

namespace Inkarr.Api.Endpoints;

internal static class ReaderEndpoints
{
    internal sealed record SaveProgressBody(
        string BookRef,
        string Title,
        string PrimaryAuthor,
        string? CoverImage,
        string Cfi,
        double Fraction,
        string? ChapterLabel);

    public static IEndpointRouteBuilder MapReaderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reader")
            .WithTags("Reader")
            .AddEndpointFilter<RequireSignedInFilter>();

        group.MapGet("/progress", HandleListProgressAsync)
            .WithName("ListReadingProgress")
            .WithSummary("Lists the signed-in user's recent reading progress entries for Continue Reading.");

        group.MapGet("/progress/{bookKey}", HandleGetProgressAsync)
            .WithName("GetReadingProgress")
            .WithSummary("Returns the signed-in user's saved reading progress for a single book.");

        group.MapPut("/progress/{bookKey}", HandleSaveProgressAsync)
            .WithName("SaveReadingProgress")
            .WithSummary("Creates or updates the signed-in user's reading progress for a single book.");

        group.MapGet("/books/{bookRef}/file", HandleGetReaderFileAsync)
            .WithName("GetReaderBookFile")
            .WithSummary("Streams a validated EPUB file with ETag and byte-range support for the embedded reader.");

        return app;
    }

    private static async Task<Results<Ok<ListReadingProgress.Response>, ProblemHttpResult>> HandleListProgressAsync(
        int? limit,
        HttpContext httpContext,
        IHandler<ListReadingProgress.Request, ListReadingProgress.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new ListReadingProgress.Request(actor.Id, limit ?? 20), cancellationToken))
            .Match<Results<Ok<ListReadingProgress.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<GetReadingProgress.Response>, ProblemHttpResult>> HandleGetProgressAsync(
        string bookKey,
        HttpContext httpContext,
        IHandler<GetReadingProgress.Request, GetReadingProgress.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return (await handler.HandleAsync(new GetReadingProgress.Request(actor.Id, bookKey), cancellationToken))
            .Match<Results<Ok<GetReadingProgress.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<Ok<SaveReadingProgress.Response>, ProblemHttpResult>> HandleSaveProgressAsync(
        string bookKey,
        SaveProgressBody body,
        HttpContext httpContext,
        IHandler<SaveReadingProgress.Request, SaveReadingProgress.Response> handler,
        CancellationToken cancellationToken)
    {
        var actor = SessionCookieHelper.GetCurrentUser(httpContext);
        if (actor is null)
        {
            return TypedResults.Problem("Unauthorized.", statusCode: StatusCodes.Status401Unauthorized);
        }

        var req = new SaveReadingProgress.Request(
            actor.Id,
            bookKey,
            body.BookRef,
            body.Title,
            body.PrimaryAuthor,
            body.CoverImage,
            body.Cfi,
            body.Fraction,
            body.ChapterLabel);
        return (await handler.HandleAsync(req, cancellationToken))
            .Match<Results<Ok<SaveReadingProgress.Response>, ProblemHttpResult>>(
                static ok => TypedResults.Ok(ok),
                static errors => errors.ToProblem());
    }

    private static async Task<Results<PhysicalFileHttpResult, ProblemHttpResult>> HandleGetReaderFileAsync(
        string bookRef,
        HttpContext httpContext,
        IHandler<GetReaderFile.Request, GetReaderFile.Response> handler,
        CancellationToken cancellationToken)
    {
        if (!BookRef.TryFrom(bookRef, out var parsed))
        {
            return TypedResults.Problem("Invalid book reference.", statusCode: StatusCodes.Status400BadRequest);
        }

        var result = await handler.HandleAsync(new GetReaderFile.Request(parsed), cancellationToken);
        if (result.IsError)
        {
            return result.Errors.ToProblem();
        }

        var file = result.Value;
        httpContext.Response.Headers.CacheControl = "private, no-cache";
        return TypedResults.PhysicalFile(
            file.FullPath,
            file.ContentType,
            file.FileName,
            file.LastModifiedUtc,
            EntityTagHeaderValue.Parse(file.EntityTag),
            enableRangeProcessing: true);
    }
}
