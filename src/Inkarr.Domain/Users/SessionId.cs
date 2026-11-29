using Vogen;

namespace Inkarr.Domain.Users;

[ValueObject<Guid>]
public readonly partial struct SessionId
{
    public static SessionId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid value) =>
        value == Guid.Empty
            ? Validation.Invalid("SessionId cannot be empty.")
            : Validation.Ok;
}
