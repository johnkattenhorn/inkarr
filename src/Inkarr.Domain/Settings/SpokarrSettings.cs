using ErrorOr;

namespace Inkarr.Domain.Settings;

public sealed class SpokarrSettings
{
    public const int SingletonId = 1;

    private SpokarrSettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public bool Enabled { get; private set; }
    public string ServerAddress { get; private set; } = string.Empty;
    public string PublicAddress { get; private set; } = string.Empty;
    public string Username { get; private set; } = string.Empty;
    public string PasswordProtected { get; private set; } = string.Empty;
    public bool AllowMemberRequests { get; private set; } = true;
    public DateTimeOffset UpdatedAt { get; private set; }

    public static SpokarrSettings CreateDefault(DateTimeOffset now) =>
        new() { Id = SingletonId, AllowMemberRequests = true, UpdatedAt = now };

    public ErrorOr<Success> Update(
        bool enabled,
        string serverAddress,
        string publicAddress,
        string username,
        string? protectedPassword,
        bool allowMemberRequests,
        DateTimeOffset now)
    {
        var cleanServer = serverAddress.Trim().TrimEnd('/');
        var cleanPublic = publicAddress.Trim().TrimEnd('/');
        var cleanUser = username.Trim();

        if ((enabled && !IsHttpUrl(cleanServer))
            || (!string.IsNullOrEmpty(cleanServer) && !IsHttpUrl(cleanServer)))
        {
            return Error.Validation("spokarr.invalid_url", "Spokarr server URL must be a valid HTTP(S) address.");
        }

        if (enabled && string.IsNullOrEmpty(cleanUser))
        {
            return Error.Validation("spokarr.username_required", "A Spokarr username is required when enabled.");
        }

        if (!string.IsNullOrEmpty(cleanPublic) && !IsHttpUrl(cleanPublic))
        {
            return Error.Validation("spokarr.invalid_public_url", "Spokarr public URL must be a valid HTTP(S) address.");
        }

        Enabled = enabled;
        ServerAddress = cleanServer;
        PublicAddress = cleanPublic;
        Username = cleanUser;
        if (protectedPassword is not null)
        {
            PasswordProtected = protectedPassword;
        }

        AllowMemberRequests = allowMemberRequests;
        UpdatedAt = now;
        return Result.Success;
    }

    public string EffectivePublicAddress() =>
        !string.IsNullOrEmpty(PublicAddress) ? PublicAddress : ServerAddress;

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
}
