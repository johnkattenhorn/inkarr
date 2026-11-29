using ErrorOr;
using FluentValidation;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Auth;

public static class SetupOwner
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);

    public sealed record Request(string Username, string? Email, string Password);

    public sealed record Response(UserSummary User, string SessionToken);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(static x => x.Username).NotEmpty().MinimumLength(2).MaximumLength(64);
            RuleFor(static x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(256);
            RuleFor(static x => x.Email).EmailAddress().When(static x => !string.IsNullOrWhiteSpace(x.Email));
        }
    }

    public sealed class Handler(
        InkarrDbContext db,
        IPasswordHasher passwordHasher,
        ITokenGenerator tokens,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var hasOwner = await db.Users
                .AsNoTracking()
                .AnyAsync(static u => u.Role == UserRole.Owner, cancellationToken);
            if (hasOwner)
            {
                return Error.Conflict("setup.already_complete", "An owner account has already been created.");
            }

            var now = clock.GetUtcNow();
            var hash = passwordHasher.Hash(request.Password);
            var created = User.CreateOwner(request.Username, request.Email, hash, now);
            if (created.IsError)
            {
                return created.Errors;
            }

            var user = created.Value;
            user.RecordLogin(now);
            var rawToken = tokens.GenerateHexToken(32);
            var session = UserSession.Create(user.Id, tokens.ComputeSha256Hex(rawToken), SessionLifetime, now);

            db.Users.Add(user);
            db.Sessions.Add(session);
            await db.SaveChangesAsync(cancellationToken);

            return new Response(UserSummary.From(user), rawToken);
        }
    }
}
