using Inkarr.Domain.Follows;

namespace Inkarr.Features.Follows;

public sealed record FollowDto(
    FollowId Id,
    string Kind,
    string TargetName,
    bool AutoRequest,
    int SeenCount,
    DateTimeOffset? LastCheckedAt,
    DateTimeOffset CreatedAt)
{
    public static FollowDto From(Follow f) =>
        new(
            f.Id,
            f.Kind,
            f.TargetName,
            f.AutoRequest,
            f.GetSeenRefs().Count,
            f.LastCheckedAt,
            f.CreatedAt);
}
