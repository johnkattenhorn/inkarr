using Vogen;

namespace Inkarr.Domain.Follows;

[ValueObject<Guid>]
public readonly partial struct FollowId
{
    public static FollowId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid value) =>
        value == Guid.Empty ? Validation.Invalid("FollowId cannot be empty.") : Validation.Ok;
}
