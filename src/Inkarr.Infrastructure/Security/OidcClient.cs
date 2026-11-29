using System.Collections.Frozen;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Serialization;
using ErrorOr;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Inkarr.Infrastructure.Security;

public sealed class OidcClient(
    IHttpClientFactory httpClientFactory,
    ITokenGenerator tokens,
    TimeProvider clock) : IOidcClient
{
    public const string HttpClientName = "oidc";

    private static readonly TimeSpan PendingTtl = TimeSpan.FromMinutes(10);

    // Reject alg=none and symmetric HMAC (HS256/384/512) to block algorithm-confusion attacks.
    private static readonly FrozenSet<string> AllowedAlgorithms = FrozenSet.ToFrozenSet(
        [
            SecurityAlgorithms.RsaSha256,
            SecurityAlgorithms.RsaSha384,
            SecurityAlgorithms.RsaSha512,
            SecurityAlgorithms.RsaSsaPssSha256,
            SecurityAlgorithms.RsaSsaPssSha384,
            SecurityAlgorithms.RsaSsaPssSha512,
            SecurityAlgorithms.EcdsaSha256,
            SecurityAlgorithms.EcdsaSha384,
            SecurityAlgorithms.EcdsaSha512,
        ],
        StringComparer.Ordinal);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, PendingAuth> _pending = new(StringComparer.Ordinal);

    public async Task<ErrorOr<string>> TestDiscoveryAsync(string issuer, CancellationToken cancellationToken)
    {
        var discovery = await FetchDiscoveryAsync(issuer, cancellationToken);
        if (discovery.IsError)
        {
            return discovery.Errors;
        }

        return discovery.Value.Issuer;
    }

    public async Task<ErrorOr<Uri>> StartAsync(OidcConfigInput config, Uri callbackUrl, CancellationToken cancellationToken)
    {
        var discovery = await FetchDiscoveryAsync(config.Issuer, cancellationToken);
        if (discovery.IsError)
        {
            return discovery.Errors;
        }

        var state = tokens.GenerateOpaqueToken(24);
        var nonce = tokens.GenerateOpaqueToken(24);
        var verifier = tokens.GenerateOpaqueToken(32);
        var challenge = tokens.ComputePkceS256Challenge(verifier);
        var now = clock.GetUtcNow();

        lock (_lock)
        {
            PruneExpiredLocked(now);
            _pending[state] = new PendingAuth(nonce, verifier, callbackUrl, now.Add(PendingTtl));
        }

        var query = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["response_type"] = "code",
            ["client_id"] = config.ClientId,
            ["redirect_uri"] = callbackUrl.AbsoluteUri,
            ["scope"] = "openid profile email",
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
        };

        var sep = discovery.Value.AuthorizationEndpoint.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var encoded = string.Join('&', query.Select(static kv =>
            $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        return new Uri(discovery.Value.AuthorizationEndpoint + sep + encoded, UriKind.Absolute);
    }

    public async Task<ErrorOr<OidcIdentity>> CompleteAsync(
        OidcConfigInput config,
        string state,
        string code,
        CancellationToken cancellationToken)
    {
        if (!TryConsumePending(state, out var pending))
        {
            return Error.Unauthorized("oidc.invalid_state", "SSO sign-in state is missing or expired.");
        }

        var discovery = await FetchDiscoveryAsync(config.Issuer, cancellationToken);
        if (discovery.IsError)
        {
            return discovery.Errors;
        }

        var tokenResult = await ExchangeCodeAsync(discovery.Value.TokenEndpoint, config, code, pending, cancellationToken);
        if (tokenResult.IsError)
        {
            return tokenResult.Errors;
        }

        return await ValidateIdTokenAsync(
            tokenResult.Value,
            discovery.Value,
            config.ClientId,
            pending.Nonce,
            config.UsernameClaim,
            clock.GetUtcNow());
    }

    public static async Task<ErrorOr<OidcIdentity>> ValidateIdTokenAsync(
        string idToken,
        OpenIdConnectConfiguration discovery,
        string expectedAudience,
        string expectedNonce,
        string usernameClaim,
        DateTimeOffset now)
    {
        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(idToken))
        {
            return Error.Unauthorized("oidc.invalid_token", "OIDC provider returned a malformed ID token.");
        }

        var parsed = handler.ReadJsonWebToken(idToken);
        if (string.IsNullOrEmpty(parsed.Alg) || !AllowedAlgorithms.Contains(parsed.Alg))
        {
            return Error.Unauthorized("oidc.unsupported_alg", "OIDC ID token uses a disallowed signature algorithm.");
        }

        var parameters = new TokenValidationParameters
        {
            ValidIssuer = discovery.Issuer,
            ValidAudience = expectedAudience,
            IssuerSigningKeys = discovery.SigningKeys,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
            LifetimeValidator = (_, expires, _, _) => expires.HasValue && expires.Value.ToUniversalTime() > now.UtcDateTime.AddMinutes(-2),
        };

        var validation = await handler.ValidateTokenAsync(idToken, parameters);
        if (!validation.IsValid)
        {
            return Error.Unauthorized("oidc.invalid_token", "OIDC ID token validation failed.");
        }

        var claims = validation.ClaimsIdentity;
        var nonce = claims.FindFirst("nonce")?.Value;
        if (!string.Equals(nonce, expectedNonce, StringComparison.Ordinal))
        {
            return Error.Unauthorized("oidc.nonce_mismatch", "OIDC nonce does not match the sign-in request.");
        }

        var subject = claims.FindFirst("sub")?.Value ?? claims.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(subject))
        {
            return Error.Unauthorized("oidc.missing_subject", "OIDC ID token is missing a subject claim.");
        }

        var username = claims.FindFirst(usernameClaim)?.Value
            ?? claims.FindFirst("preferred_username")?.Value;
        var email = claims.FindFirst("email")?.Value ?? claims.FindFirst(ClaimTypes.Email)?.Value;
        var verifiedClaim = claims.FindFirst("email_verified")?.Value;
        var emailVerified = string.Equals(verifiedClaim, "true", StringComparison.OrdinalIgnoreCase);

        return new OidcIdentity(subject, username, email, emailVerified);
    }

    private bool TryConsumePending(string state, out PendingAuth pending)
    {
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            PruneExpiredLocked(now);
            if (_pending.Remove(state, out var found) && found.ExpiresAt > now)
            {
                pending = found;
                return true;
            }
        }

        pending = new PendingAuth(string.Empty, string.Empty, new Uri("about:blank"), DateTimeOffset.MinValue);
        return false;
    }

    private void PruneExpiredLocked(DateTimeOffset now)
    {
        var expired = _pending.Where(kv => kv.Value.ExpiresAt <= now).Select(static kv => kv.Key).ToArray();
        foreach (var key in expired)
        {
            _pending.Remove(key);
        }
    }

    private async Task<ErrorOr<OpenIdConnectConfiguration>> FetchDiscoveryAsync(string issuer, CancellationToken cancellationToken)
    {
        var baseUri = issuer.TrimEnd('/');
        var discoveryUrl = new Uri($"{baseUri}/.well-known/openid-configuration", UriKind.Absolute);
        var client = httpClientFactory.CreateClient(HttpClientName);

        string json;
        try
        {
            using var response = await client.GetAsync(discoveryUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Error.Failure("oidc.discovery_failed", string.Create(
                    CultureInfo.InvariantCulture,
                    $"OIDC discovery returned HTTP {(int)response.StatusCode}."));
            }

            json = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException)
        {
            return Error.Failure("oidc.unreachable", "Unable to reach the OIDC provider.");
        }

        var config = OpenIdConnectConfiguration.Create(json);
        if (string.IsNullOrWhiteSpace(config.AuthorizationEndpoint)
            || string.IsNullOrWhiteSpace(config.TokenEndpoint)
            || string.IsNullOrWhiteSpace(config.JwksUri))
        {
            return Error.Failure("oidc.discovery_incomplete", "OIDC discovery document is missing required endpoints.");
        }

        try
        {
            using var jwksResponse = await client.GetAsync(new Uri(config.JwksUri, UriKind.Absolute), cancellationToken);
            if (!jwksResponse.IsSuccessStatusCode)
            {
                return Error.Failure("oidc.jwks_failed", "Unable to load signing keys from OIDC provider.");
            }

            var jwksJson = await jwksResponse.Content.ReadAsStringAsync(cancellationToken);
            var keySet = new JsonWebKeySet(jwksJson);
            foreach (var key in keySet.GetSigningKeys())
            {
                config.SigningKeys.Add(key);
            }
        }
        catch (HttpRequestException)
        {
            return Error.Failure("oidc.jwks_unreachable", "Unable to reach OIDC provider JWKS endpoint.");
        }

        return config;
    }

    private async Task<ErrorOr<string>> ExchangeCodeAsync(
        string tokenEndpoint,
        OidcConfigInput config,
        string code,
        PendingAuth pending,
        CancellationToken cancellationToken)
    {
        var form = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = pending.CallbackUrl.AbsoluteUri,
            ["client_id"] = config.ClientId,
            ["code_verifier"] = pending.CodeVerifier,
        };
        if (!string.IsNullOrEmpty(config.ClientSecret))
        {
            form["client_secret"] = config.ClientSecret;
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var content = new FormUrlEncodedContent(form);
            using var response = await client.PostAsync(new Uri(tokenEndpoint, UriKind.Absolute), content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Error.Unauthorized("oidc.token_exchange_failed", "OIDC provider rejected the authorization code.");
            }

            var payload = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
            if (string.IsNullOrWhiteSpace(payload?.IdToken))
            {
                return Error.Unauthorized("oidc.no_id_token", "OIDC provider response did not include an ID token.");
            }

            return payload.IdToken;
        }
        catch (HttpRequestException)
        {
            return Error.Failure("oidc.token_unreachable", "Unable to reach OIDC token endpoint.");
        }
    }

    private sealed record PendingAuth(string Nonce, string CodeVerifier, Uri CallbackUrl, DateTimeOffset ExpiresAt);

    private sealed record TokenResponse([property: JsonPropertyName("id_token")] string? IdToken);
}
