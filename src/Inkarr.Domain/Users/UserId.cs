using Vogen;

namespace Inkarr.Domain.Users;

[ValueObject<Guid>]
public readonly partial struct UserId
{
    public static UserId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid value) =>
        value == Guid.Empty
            ? Validation.Invalid("UserId cannot be empty.")
            : Validation.Ok;
}
