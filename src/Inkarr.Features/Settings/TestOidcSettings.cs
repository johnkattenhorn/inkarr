using ErrorOr;
using FluentValidation;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Security;

namespace Inkarr.Features.Settings;

public static class TestOidcSettings
{
    public sealed record Request(string Issuer);

    public sealed record Response(string DiscoveredIssuer);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(static x => x.Issuer)
                .NotEmpty()
                .Must(static u => Uri.TryCreate(u.Trim(), UriKind.Absolute, out var uri)
                    && (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
                .WithMessage("Issuer must be a valid HTTP(S) URL.");
        }
    }

    public sealed class Handler(IOidcClient oidc) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var result = await oidc.TestDiscoveryAsync(request.Issuer, cancellationToken);
            if (result.IsError)
            {
                return result.Errors;
            }

            return new Response(result.Value);
        }
    }
}
