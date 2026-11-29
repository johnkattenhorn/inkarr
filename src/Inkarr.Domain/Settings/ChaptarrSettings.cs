using ErrorOr;

namespace Inkarr.Domain.Settings;

public sealed class ChaptarrSettings
{
    public const int SingletonId = 1;

    private ChaptarrSettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public bool Enabled { get; private set; }
    public string ServerAddress { get; private set; } = string.Empty;
    public string ApiKeyProtected { get; private set; } = string.Empty;
    public string RootFolderPath { get; private set; } = string.Empty;
    public int? QualityProfileId { get; private set; }
    public int? MetadataProfileId { get; private set; }
    public string PathFrom { get; private set; } = string.Empty;
    public string PathTo { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ChaptarrSettings CreateDefault(DateTimeOffset now) =>
        new() { Id = SingletonId, UpdatedAt = now };

    public ErrorOr<Success> Update(
        bool enabled,
        string serverAddress,
        string? protectedApiKey,
        string rootFolderPath,
        int? qualityProfileId,
        int? metadataProfileId,
        string pathFrom,
        string pathTo,
        DateTimeOffset now)
    {
        var cleanUrl = serverAddress.Trim().TrimEnd('/');
        if (enabled)
        {
            if (!Uri.TryCreate(cleanUrl, UriKind.Absolute, out var uri)
                || (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                return Error.Validation("chaptarr.invalid_url", "Chaptarr URL must be a valid HTTP(S) address.");
            }
        }

        Enabled = enabled;
        ServerAddress = cleanUrl;
        if (protectedApiKey is not null)
        {
            ApiKeyProtected = protectedApiKey;
        }

        RootFolderPath = rootFolderPath.Trim();
        QualityProfileId = qualityProfileId is > 0 ? qualityProfileId : null;
        MetadataProfileId = metadataProfileId is > 0 ? metadataProfileId : null;
        PathFrom = pathFrom.Trim().TrimEnd('/');
        PathTo = pathTo.Trim().TrimEnd('/');
        UpdatedAt = now;
        return Result.Success;
    }

    public string MapPath(string remotePath)
    {
        if (string.IsNullOrEmpty(PathFrom) || string.IsNullOrEmpty(PathTo) || string.IsNullOrEmpty(remotePath))
        {
            return remotePath;
        }

        if (string.Equals(remotePath, PathFrom, StringComparison.Ordinal)
            || remotePath.StartsWith(PathFrom + "/", StringComparison.Ordinal))
        {
            return PathTo + remotePath[PathFrom.Length..];
        }

        return remotePath;
    }
}
