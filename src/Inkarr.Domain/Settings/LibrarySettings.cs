using ErrorOr;

namespace Inkarr.Domain.Settings;

public sealed class LibrarySettings
{
    public const int SingletonId = 1;
    private static readonly string[] AllowedProviders = ["None", "BookLore", "Audiobookshelf", "Kavita", "Komga", "CalibreWeb", "LocalFolder"];

    private LibrarySettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public string Provider { get; private set; } = "LocalFolder";
    public string ServerAddress { get; private set; } = string.Empty;
    public string PublicAddress { get; private set; } = string.Empty;
    public string Username { get; private set; } = string.Empty;
    public string ApiKeyProtected { get; private set; } = string.Empty;
    public string LibraryId { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; }

    public static LibrarySettings CreateDefault(DateTimeOffset now) =>
        new() { Id = SingletonId, UpdatedAt = now };

    public ErrorOr<Success> Update(
        string provider,
        string serverAddress,
        string publicAddress,
        string? protectedApiKey,
        string libraryId,
        DateTimeOffset now,
        string username = "")
    {
        var matched = AllowedProviders.FirstOrDefault(p => string.Equals(p, provider.Trim(), StringComparison.OrdinalIgnoreCase));
        if (matched is null)
        {
            return Error.Validation("library.invalid_provider", "Library provider must be None, BookLore, Audiobookshelf, Kavita, Komga, CalibreWeb, or LocalFolder.");
        }

        var cleanBase = serverAddress.Trim().TrimEnd('/');
        var cleanPublic = publicAddress.Trim().TrimEnd('/');
        if (matched is "BookLore" or "Audiobookshelf" or "Kavita" or "Komga" or "CalibreWeb")
        {
            if (!Uri.TryCreate(cleanBase, UriKind.Absolute, out var uri)
                || (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                return Error.Validation("library.invalid_url", "Library server URL must be a valid HTTP(S) address.");
            }
        }

        Provider = matched;
        ServerAddress = cleanBase;
        PublicAddress = string.IsNullOrEmpty(cleanPublic) ? cleanBase : cleanPublic;
        Username = username.Trim();
        if (protectedApiKey is not null)
        {
            ApiKeyProtected = protectedApiKey;
        }

        LibraryId = libraryId.Trim();
        UpdatedAt = now;
        return Result.Success;
    }
}
