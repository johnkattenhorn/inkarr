using Inkarr.Api.Http;
using Inkarr.Api.Security;
using Inkarr.Domain.Books;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Catalog;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class CatalogEndpoints
{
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
}
