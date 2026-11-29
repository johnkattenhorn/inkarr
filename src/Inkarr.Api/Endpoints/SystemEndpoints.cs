using Inkarr.Api.Http;
using Inkarr.Features.Abstractions;
using Inkarr.Features.System;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inkarr.Api.Endpoints;

internal static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", async Task<Results<Ok<GetSystemStatus.Response>, ProblemHttpResult>> (
                IHandler<GetSystemStatus.Request, GetSystemStatus.Response> handler,
                CancellationToken cancellationToken) =>
            (await handler.HandleAsync(new GetSystemStatus.Request(), cancellationToken))
                .Match<Results<Ok<GetSystemStatus.Response>, ProblemHttpResult>>(
                    static ok => TypedResults.Ok(ok),
                    static errors => errors.ToProblem()))
            .WithName("GetSystemStatus")
            .WithSummary("Returns Inkarr version, setup status, and summary counts.");

        return app;
    }
}
