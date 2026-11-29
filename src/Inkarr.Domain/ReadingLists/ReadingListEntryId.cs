using Vogen;

namespace Inkarr.Domain.ReadingLists;

[ValueObject<Guid>]
public readonly partial struct ReadingListEntryId
{
    public static ReadingListEntryId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid value) =>
        value == Guid.Empty ? Validation.Invalid("ReadingListEntryId cannot be empty.") : Validation.Ok;
}
