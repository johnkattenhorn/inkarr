using System.Collections.Frozen;
using ErrorOr;

namespace Inkarr.Domain.Settings;

public sealed class DownloadClientSettings
{
    public static readonly FrozenDictionary<string, string> KnownProtocols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["sabnzbd"] = "usenet",
        ["nzbget"] = "usenet",
        ["qbittorrent"] = "torrent",
        ["transmission"] = "torrent",
        ["deluge"] = "torrent",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private DownloadClientSettings()
    {
    }

    public string ClientKind { get; private set; } = string.Empty;
    public string Protocol { get; private set; } = string.Empty;
    public bool Enabled { get; private set; }
    public int Priority { get; private set; } = 1;
    public string ServerAddress { get; private set; } = string.Empty;
    public string Username { get; private set; } = string.Empty;
    public string SecretProtected { get; private set; } = string.Empty;
    public string Category { get; private set; } = "ebooks";
    public string PathFrom { get; private set; } = string.Empty;
    public string PathTo { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ErrorOr<DownloadClientSettings> CreateDefault(string clientKind, int priority, DateTimeOffset now)
    {
        var key = clientKind.Trim().ToUpperInvariant() switch
        {
            "SABNZBD" => "sabnzbd",
            "NZBGET" => "nzbget",
            "QBITTORRENT" => "qbittorrent",
            "TRANSMISSION" => "transmission",
            "DELUGE" => "deluge",
            _ => string.Empty,
        };

        if (key.Length == 0 || !KnownProtocols.TryGetValue(key, out var protocol))
        {
            return Error.Validation("download_client.unknown", "Download client must be sabnzbd, nzbget, qbittorrent, transmission, or deluge.");
        }

        return new DownloadClientSettings
        {
            ClientKind = key,
            Protocol = protocol,
            Priority = Math.Clamp(priority, 1, 100),
            UpdatedAt = now,
        };
    }

    public ErrorOr<Success> Update(
        bool enabled,
        int priority,
        string serverAddress,
        string username,
        string? secretProtected,
        string category,
        string pathFrom,
        string pathTo,
        DateTimeOffset now)
    {
        var cleanUrl = serverAddress.Trim().TrimEnd('/');
        if (enabled && (!Uri.TryCreate(cleanUrl, UriKind.Absolute, out var uri)
            || (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))))
        {
            return Error.Validation("download_client.invalid_url", "Download client URL must be a valid HTTP(S) address.");
        }

        Enabled = enabled;
        Priority = Math.Clamp(priority, 1, 100);
        ServerAddress = cleanUrl;
        Username = username.Trim();
        if (secretProtected is not null)
        {
            SecretProtected = secretProtected;
        }

        Category = string.IsNullOrWhiteSpace(category) ? "ebooks" : category.Trim();
        PathFrom = pathFrom.Trim().TrimEnd('/');
        PathTo = pathTo.Trim().TrimEnd('/');
        UpdatedAt = now;
        return Result.Success;
    }

    public string MapPath(string remotePath)
    {
        if (string.IsNullOrEmpty(PathFrom) || string.IsNullOrEmpty(PathTo))
        {
            return remotePath;
        }

        return remotePath.StartsWith(PathFrom, StringComparison.Ordinal)
            ? PathTo + remotePath[PathFrom.Length..]
            : remotePath;
    }
}
