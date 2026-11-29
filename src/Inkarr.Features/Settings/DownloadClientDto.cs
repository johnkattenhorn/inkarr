using Inkarr.Domain.Settings;

namespace Inkarr.Features.Settings;

public sealed record DownloadClientDto(
    string ClientKind,
    string Protocol,
    bool Enabled,
    int Priority,
    string ServerAddress,
    string Username,
    bool HasSecret,
    string Category,
    string PathFrom,
    string PathTo)
{
    public static DownloadClientDto From(DownloadClientSettings s) =>
        new(
            s.ClientKind,
            s.Protocol,
            s.Enabled,
            s.Priority,
            s.ServerAddress,
            s.Username,
            !string.IsNullOrEmpty(s.SecretProtected),
            s.Category,
            s.PathFrom,
            s.PathTo);
}
