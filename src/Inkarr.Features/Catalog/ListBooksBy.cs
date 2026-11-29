using ErrorOr;
using FluentValidation;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Catalog;
using Inkarr.Infrastructure.Library;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;

namespace Inkarr.Features.Catalog;

public static class ListBooksBy
{
    private static readonly string[] AllowedKinds = ["POPULAR", "NEW", "GENRE", "AUTHOR", "SERIES"];

    public sealed record Request(string Kind, string Name, int Limit = 40);

    public sealed record Response(string Kind, string Name, IReadOnlyList<CatalogBookDto> Items);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(static x => x.Kind)
                .NotEmpty()
                .Must(static k => AllowedKinds.Contains(k.Trim().ToUpperInvariant(), StringComparer.Ordinal))
                .WithMessage("List kind must be popular, new, genre, author, or series.");
            RuleFor(static x => x.Name)
                .NotEmpty()
                .When(static x => !string.Equals(x.Kind, "popular", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(x.Kind, "new", StringComparison.OrdinalIgnoreCase));
        }
    }

    public sealed class Handler(
        InkarrDbContext db,
        ISecretProtector secrets,
        ICatalogService catalog,
        ILibraryService library,
        LibraryPathOptions libraryPath,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var config = await CatalogConfigLoader.LoadAsync(db, secrets, clock, cancellationToken);
            var result = await catalog.ListByAsync(
                config,
                request.Kind,
                request.Name ?? string.Empty,
                Math.Clamp(request.Limit, 1, 50),
                cancellationToken);
            if (result.IsError)
            {
                return result.Errors;
            }

            var items = await CatalogConfigLoader.AnnotateAsync(db, secrets, library, libraryPath, clock, result.Value, cancellationToken);
            return new Response(request.Kind.Trim(), request.Name?.Trim() ?? string.Empty, items);
        }
    }
}
