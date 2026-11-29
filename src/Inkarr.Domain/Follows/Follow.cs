using ErrorOr;
using Inkarr.Domain.Users;

namespace Inkarr.Domain.Follows;

public sealed class Follow
{
    private Follow()
    {
    }

    public FollowId Id { get; private set; }
    public UserId UserId { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string TargetKey { get; private set; } = string.Empty;
    public string TargetName { get; private set; } = string.Empty;
    public bool AutoRequest { get; private set; } = true;
    public string SeenBookRefsCsv { get; private set; } = string.Empty;
    public DateTimeOffset? LastCheckedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ErrorOr<Follow> Create(
        UserId userId,
        string kind,
        string targetName,
        bool autoRequest,
        DateTimeOffset now)
    {
        var cleanKind = kind.Trim().ToUpperInvariant() switch
        {
            "AUTHOR" => "Author",
            "SERIES" => "Series",
            _ => string.Empty,
        };
        if (cleanKind.Length == 0)
        {
            return Error.Validation("follow.invalid_kind", "Follow kind must be Author or Series.");
        }

        var cleanName = targetName.Trim();
        if (cleanName.Length == 0 || cleanName.Length > 200)
        {
            return Error.Validation("follow.invalid_name", "Target name must be between 1 and 200 characters.");
        }

        return new Follow
        {
            Id = FollowId.New(),
            UserId = userId,
            Kind = cleanKind,
            TargetKey = $"{cleanKind.ToUpperInvariant()}:{cleanName.ToUpperInvariant()}",
            TargetName = cleanName,
            AutoRequest = autoRequest,
            CreatedAt = now,
        };
    }

    public IReadOnlySet<string> GetSeenRefs() =>
        SeenBookRefsCsv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public void RecordChecked(IEnumerable<string> seenRefs, DateTimeOffset now)
    {
        var all = new HashSet<string>(GetSeenRefs(), StringComparer.OrdinalIgnoreCase);
        foreach (var r in seenRefs)
        {
            if (!string.IsNullOrWhiteSpace(r))
            {
                all.Add(r.Trim());
            }
        }

        SeenBookRefsCsv = string.Join(',', all.Order(StringComparer.OrdinalIgnoreCase).Take(500));
        LastCheckedAt = now;
    }
}
