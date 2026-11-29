using ErrorOr;
using FluentValidation;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Inkarr.Infrastructure.Security;

namespace Inkarr.Features.Invites;

public static class CreateInvite
{
    public sealed record Request(UserId ActorUserId, string? Label, int ExpiresInDays, int? MaxUses);

    public sealed record Response(
        InviteId Id,
        string Token,
        string Label,
        DateTimeOffset ExpiresAt,
        int? MaxUses);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(static x => x.ExpiresInDays).InclusiveBetween(1, 30);
            RuleFor(static x => x.MaxUses).InclusiveBetween(1, 100).When(static x => x.MaxUses.HasValue);
            RuleFor(static x => x.Label).MaximumLength(80);
        }
    }

    public sealed class Handler(
        InkarrDbContext db,
        ITokenGenerator tokens,
        TimeProvider clock) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            // 24 bytes = 192 bits of entropy (48 hex chars).
            var rawToken = tokens.GenerateHexToken(24);
            var tokenHash = tokens.ComputeSha256Hex(rawToken);
            var created = InviteLink.Create(
                tokenHash,
                request.Label,
                request.ActorUserId,
                request.ExpiresInDays,
                request.MaxUses,
                clock.GetUtcNow());
            if (created.IsError)
            {
                return created.Errors;
            }

            var invite = created.Value;
            db.Invites.Add(invite);
            await db.SaveChangesAsync(cancellationToken);

            return new Response(invite.Id, rawToken, invite.Label, invite.ExpiresAt, invite.MaxUses);
        }
    }
}
