using Vogen;

namespace Inkarr.Domain.Users;

[ValueObject<Guid>]
public readonly partial struct InviteId
{
    public static InviteId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid value) =>
        value == Guid.Empty
            ? Validation.Invalid("InviteId cannot be empty.")
            : Validation.Ok;
}
