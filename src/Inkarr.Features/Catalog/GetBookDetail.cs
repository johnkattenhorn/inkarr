using ErrorOr;
using Inkarr.Domain.Books;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;

namespace Inkarr.Features.Catalog;

public static class GetBookDetail
{
    public sealed record Request(BookRef BookRef);

    public sealed record Response(CatalogBookDto Book);

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var config = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var result = await catalog.GetBookAsync(config, request.BookRef, cancellationToken);
            if (result.IsError)
            {
                return result.Errors;
            }

            var annotated = await CatalogConfigLoader.AnnotateAsync(db, [result.Value], cancellationToken);
            return new Response(annotated[0]);
        }
    }
}
