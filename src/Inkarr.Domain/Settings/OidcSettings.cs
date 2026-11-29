using ErrorOr;

namespace Inkarr.Domain.Settings;

public sealed class OidcSettings
{
    public const int SingletonId = 1;

    private OidcSettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public bool Enabled { get; private set; }
    public string Issuer { get; private set; } = string.Empty;
    public string ClientId { get; private set; } = string.Empty;
    public string ClientSecretProtected { get; private set; } = string.Empty;
    public string ButtonLabel { get; private set; } = "SSO";
    public string UsernameClaim { get; private set; } = "preferred_username";
    public bool HidePasswordForm { get; private set; }
    public bool AutoLaunch { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static OidcSettings CreateDefault(DateTimeOffset now) =>
        new() { Id = SingletonId, UpdatedAt = now };

    public ErrorOr<Success> Update(
        bool enabled,
        string issuer,
        string clientId,
        string? protectedClientSecret,
        string buttonLabel,
        string usernameClaim,
        bool hidePasswordForm,
        bool autoLaunch,
        DateTimeOffset now)
    {
        var cleanIssuer = issuer.Trim().TrimEnd('/');
        var cleanClientId = clientId.Trim();

        if (enabled)
        {
            if (!Uri.TryCreate(cleanIssuer, UriKind.Absolute, out var uri)
                || (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
            {
                return Error.Validation("oidc.invalid_issuer", "OIDC issuer must be a valid HTTP(S) URL.");
            }

            if (cleanClientId.Length == 0)
            {
                return Error.Validation("oidc.client_id_required", "OIDC client ID is required when SSO is enabled.");
            }
        }

        var cleanLabel = string.IsNullOrWhiteSpace(buttonLabel) ? "SSO" : buttonLabel.Trim();
        if (cleanLabel.Length > 40)
        {
            cleanLabel = cleanLabel[..40];
        }

        var cleanClaim = string.IsNullOrWhiteSpace(usernameClaim) ? "preferred_username" : usernameClaim.Trim();

        Enabled = enabled;
        Issuer = cleanIssuer;
        ClientId = cleanClientId;
        if (protectedClientSecret is not null)
        {
            ClientSecretProtected = protectedClientSecret;
        }

        ButtonLabel = cleanLabel;
        UsernameClaim = cleanClaim;
        HidePasswordForm = hidePasswordForm;
        AutoLaunch = autoLaunch;
        UpdatedAt = now;
        return Result.Success;
    }
}
