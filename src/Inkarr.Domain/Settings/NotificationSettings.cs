using ErrorOr;

namespace Inkarr.Domain.Settings;

public sealed class NotificationSettings
{
    public const int SingletonId = 1;

    private NotificationSettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public bool DiscordEnabled { get; private set; }
    public string DiscordWebhookProtected { get; private set; } = string.Empty;
    public bool NtfyEnabled { get; private set; }
    public string NtfyAddress { get; private set; } = "https://ntfy.sh";
    public string NtfyTopic { get; private set; } = string.Empty;
    public string NtfyTokenProtected { get; private set; } = string.Empty;
    public bool NotifyOnRequest { get; private set; } = true;
    public bool NotifyOnAvailable { get; private set; } = true;
    public bool NotifyOnFailed { get; private set; } = true;
    public DateTimeOffset UpdatedAt { get; private set; }

    public static NotificationSettings CreateDefault(DateTimeOffset now) =>
        new() { Id = SingletonId, UpdatedAt = now };

    public ErrorOr<Success> Update(
        bool discordEnabled,
        string? discordWebhookProtected,
        bool ntfyEnabled,
        string ntfyAddress,
        string ntfyTopic,
        string? ntfyTokenProtected,
        bool notifyOnRequest,
        bool notifyOnAvailable,
        bool notifyOnFailed,
        DateTimeOffset now)
    {
        var cleanNtfy = string.IsNullOrWhiteSpace(ntfyAddress) ? "https://ntfy.sh" : ntfyAddress.Trim().TrimEnd('/');
        if (ntfyEnabled)
        {
            if (!Uri.TryCreate(cleanNtfy, UriKind.Absolute, out var uri)
                || (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                return Error.Validation("notify.invalid_ntfy_url", "ntfy server URL must be a valid HTTP(S) address.");
            }

            if (string.IsNullOrWhiteSpace(ntfyTopic))
            {
                return Error.Validation("notify.ntfy_topic_required", "ntfy topic is required when ntfy is enabled.");
            }
        }

        DiscordEnabled = discordEnabled;
        if (discordWebhookProtected is not null)
        {
            DiscordWebhookProtected = discordWebhookProtected;
        }

        NtfyEnabled = ntfyEnabled;
        NtfyAddress = cleanNtfy;
        NtfyTopic = ntfyTopic.Trim().Trim('/');
        if (ntfyTokenProtected is not null)
        {
            NtfyTokenProtected = ntfyTokenProtected;
        }

        NotifyOnRequest = notifyOnRequest;
        NotifyOnAvailable = notifyOnAvailable;
        NotifyOnFailed = notifyOnFailed;
        UpdatedAt = now;
        return Result.Success;
    }
}
