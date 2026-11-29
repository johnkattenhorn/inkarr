using Vogen;

namespace Inkarr.Domain.Requests;

[ValueObject<Guid>]
public readonly partial struct RequestId
{
    public static RequestId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid value) =>
        value == Guid.Empty
            ? Validation.Invalid("RequestId cannot be empty.")
            : Validation.Ok;
}
