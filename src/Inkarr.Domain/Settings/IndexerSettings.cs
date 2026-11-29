using ErrorOr;

namespace Inkarr.Domain.Settings;

public sealed class IndexerSettings
{
    public const int SingletonId = 1;
    public const string DefaultCategories = "7020,7000";

    private IndexerSettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public bool ProwlarrEnabled { get; private set; }
    public string ProwlarrAddress { get; private set; } = string.Empty;
    public string ProwlarrApiKeyProtected { get; private set; } = string.Empty;
    public string ProwlarrCategories { get; private set; } = DefaultCategories;
    public bool NewznabEnabled { get; private set; }
    public string NewznabAddress { get; private set; } = string.Empty;
    public string NewznabApiKeyProtected { get; private set; } = string.Empty;
    public string NewznabCategories { get; private set; } = DefaultCategories;
    public bool AutoPickEnabled { get; private set; } = true;
    public bool RequireAuthor { get; private set; }
    public int MinAutoScore { get; private set; } = 50;
    public DateTimeOffset UpdatedAt { get; private set; }

    public static IndexerSettings CreateDefault(DateTimeOffset now) =>
        new() { Id = SingletonId, UpdatedAt = now };

    public ErrorOr<Success> Update(
        bool prowlarrEnabled,
        string prowlarrAddress,
        string? prowlarrApiKeyProtected,
        string prowlarrCategories,
        bool newznabEnabled,
        string newznabAddress,
        string? newznabApiKeyProtected,
        string newznabCategories,
        bool autoPickEnabled,
        bool requireAuthor,
        int minAutoScore,
        DateTimeOffset now)
    {
        var cleanProwlarr = prowlarrAddress.Trim().TrimEnd('/');
        if (prowlarrEnabled && !IsHttpAddress(cleanProwlarr))
        {
            return Error.Validation("indexer.invalid_prowlarr_url", "Prowlarr URL must be a valid HTTP(S) address.");
        }

        var cleanNewznab = newznabAddress.Trim().TrimEnd('/');
        if (newznabEnabled && !IsHttpAddress(cleanNewznab))
        {
            return Error.Validation("indexer.invalid_newznab_url", "Newznab URL must be a valid HTTP(S) address.");
        }

        ProwlarrEnabled = prowlarrEnabled;
        ProwlarrAddress = cleanProwlarr;
        if (prowlarrApiKeyProtected is not null)
        {
            ProwlarrApiKeyProtected = prowlarrApiKeyProtected;
        }

        ProwlarrCategories = string.IsNullOrWhiteSpace(prowlarrCategories) ? DefaultCategories : prowlarrCategories.Trim();
        NewznabEnabled = newznabEnabled;
        NewznabAddress = cleanNewznab;
        if (newznabApiKeyProtected is not null)
        {
            NewznabApiKeyProtected = newznabApiKeyProtected;
        }

        NewznabCategories = string.IsNullOrWhiteSpace(newznabCategories) ? DefaultCategories : newznabCategories.Trim();
        AutoPickEnabled = autoPickEnabled;
        RequireAuthor = requireAuthor;
        MinAutoScore = Math.Clamp(minAutoScore, 10, 100);
        UpdatedAt = now;
        return Result.Success;
    }

    private static bool IsHttpAddress(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
}
