using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ErrorOr;
using Inkarr.Infrastructure.Catalog;

namespace Inkarr.Infrastructure.Notifications;

public sealed class NotificationService(IHttpClientFactory httpClientFactory) : INotificationService
{
    public const string HttpClientName = "notifications";

    public async Task NotifyAsync(
        NotificationRuntimeConfig config,
        NotificationEvent notification,
        CancellationToken cancellationToken)
    {
        var s = config.Settings;
        var shouldSend = notification.Kind switch
        {
            "requested" => s.NotifyOnRequest,
            "available" => s.NotifyOnAvailable,
            "failed" => s.NotifyOnFailed,
            _ => true,
        };
        if (!shouldSend)
        {
            return;
        }

        if (s.DiscordEnabled && !string.IsNullOrEmpty(config.DiscordWebhookAddress))
        {
            _ = await SendDiscordAsync(config.DiscordWebhookAddress, notification, cancellationToken);
        }

        if (s.NtfyEnabled && !string.IsNullOrEmpty(s.NtfyAddress) && !string.IsNullOrEmpty(s.NtfyTopic))
        {
            _ = await SendNtfyAsync(s.NtfyAddress, s.NtfyTopic, config.NtfyToken, notification, cancellationToken);
        }
    }

    public Task<ErrorOr<Success>> TestDiscordAsync(string webhookAddress, CancellationToken cancellationToken) =>
        SendDiscordAsync(
            webhookAddress,
            new NotificationEvent("test", "Inkarr test notification", "Discord alerts are wired up for your eBook library.", null),
            cancellationToken);

    public Task<ErrorOr<Success>> TestNtfyAsync(
        string serverAddress,
        string topic,
        string token,
        CancellationToken cancellationToken) =>
        SendNtfyAsync(
            serverAddress,
            topic,
            token,
            new NotificationEvent("test", "Inkarr test notification", "ntfy alerts are wired up for your eBook library.", null),
            cancellationToken);

    private async Task<ErrorOr<Success>> SendDiscordAsync(
        string webhookAddress,
        NotificationEvent ev,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(webhookAddress.Trim(), UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation("discord.invalid_webhook", "Discord webhook must be an HTTPS URL.");
        }

        var color = ev.Kind switch
        {
            "available" => 0x3ECF8E,
            "failed" => 0xE55353,
            _ => 0x7C6BFF,
        };
        var payload = JsonSerializer.Serialize(new
        {
            embeds = new[]
            {
                new
                {
                    title = ev.Title,
                    description = ev.Message,
                    url = ev.Link,
                    color,
                },
            },
        });

        using var req = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            return res.IsSuccessStatusCode
                ? Result.Success
                : UpstreamError.Transient("discord.http_error", $"Discord returned HTTP {(int)res.StatusCode}.");
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("discord.unreachable", "Unable to reach Discord webhook.");
        }
    }

    private async Task<ErrorOr<Success>> SendNtfyAsync(
        string serverAddress,
        string topic,
        string token,
        NotificationEvent ev,
        CancellationToken cancellationToken)
    {
        var cleanBase = serverAddress.Trim().TrimEnd('/');
        var cleanTopic = topic.Trim().Trim('/');
        if (string.IsNullOrEmpty(cleanBase) || string.IsNullOrEmpty(cleanTopic))
        {
            return Error.Validation("ntfy.incomplete", "ntfy server URL and topic are required.");
        }

        var url = $"{cleanBase}/{Uri.EscapeDataString(cleanTopic)}";
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Absolute))
        {
            Content = new StringContent(ev.Message, Encoding.UTF8, "text/plain"),
        };
        req.Headers.Add("Title", ev.Title);
        req.Headers.Add("Tags", ev.Kind is "available" ? "books,white_check_mark" : "books");
        if (!string.IsNullOrWhiteSpace(ev.Link))
        {
            req.Headers.Add("Click", ev.Link);
        }

        if (!string.IsNullOrEmpty(token))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var res = await client.SendAsync(req, cancellationToken);
            return res.IsSuccessStatusCode
                ? Result.Success
                : UpstreamError.Transient("ntfy.http_error", $"ntfy returned HTTP {(int)res.StatusCode}.");
        }
        catch (HttpRequestException)
        {
            return UpstreamError.Transient("ntfy.unreachable", "Unable to reach ntfy server.");
        }
    }
}
