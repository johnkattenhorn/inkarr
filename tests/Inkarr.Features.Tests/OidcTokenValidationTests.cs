using System.Security.Cryptography;
using System.Text;
using Inkarr.Infrastructure.Security;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Inkarr.Features.Tests;

internal sealed class OidcTokenValidationTests
{
    private const string Issuer = "https://auth.example.com";
    private const string ClientId = "inkarr-web";
    private const string Nonce = "nonce-xyz-123";
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Valid_rs256_token_returns_identity_claims()
    {
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa) { KeyId = "k1" };
        var discovery = CreateDiscovery(key);
        var token = SignToken(
            new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
            Issuer,
            ClientId,
            Nonce,
            Now.AddMinutes(10));

        var result = await OidcClient.ValidateIdTokenAsync(token, discovery, ClientId, Nonce, "preferred_username", Now);

        await Assert.That(result.IsError).IsFalse();
        await Assert.That(result.Value.Subject).IsEqualTo("sub-1");
        await Assert.That(result.Value.Username).IsEqualTo("alice");
        await Assert.That(result.Value.Email).IsEqualTo("alice@example.com");
        await Assert.That(result.Value.EmailVerified).IsTrue();
    }

    [Test]
    public async Task Unsigned_none_algorithm_token_is_rejected()
    {
        using var rsa = RSA.Create(2048);
        var discovery = CreateDiscovery(new RsaSecurityKey(rsa));
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");
        var payload = Base64UrlEncoder.Encode(
            $$"""{"iss":"{{Issuer}}","aud":"{{ClientId}}","sub":"sub-1","nonce":"{{Nonce}}","exp":{{Now.AddHours(1).ToUnixTimeSeconds()}}}""");
        var unsignedToken = $"{header}.{payload}.";

        var result = await OidcClient.ValidateIdTokenAsync(unsignedToken, discovery, ClientId, Nonce, "preferred_username", Now);

        await Assert.That(result.IsError).IsTrue();
        await Assert.That(result.FirstError.Code).IsEqualTo("oidc.unsupported_alg");
    }

    [Test]
    public async Task Symmetric_hs256_token_is_rejected_to_prevent_alg_confusion()
    {
        using var rsa = RSA.Create(2048);
        var hmacKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("super-secret-symmetric-key-for-test-32bytes!!"));
        var discovery = CreateDiscovery(new RsaSecurityKey(rsa));
        var token = SignToken(
            new SigningCredentials(hmacKey, SecurityAlgorithms.HmacSha256),
            Issuer,
            ClientId,
            Nonce,
            Now.AddMinutes(10));

        var result = await OidcClient.ValidateIdTokenAsync(token, discovery, ClientId, Nonce, "preferred_username", Now);

        await Assert.That(result.IsError).IsTrue();
        await Assert.That(result.FirstError.Code).IsEqualTo("oidc.unsupported_alg");
    }

    [Test]
    public async Task Wrong_nonce_audience_or_expired_token_is_rejected()
    {
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa) { KeyId = "k1" };
        var discovery = CreateDiscovery(key);
        var creds = new SigningCredentials(key, SecurityAlgorithms.RsaSha256);

        var badNonce = SignToken(creds, Issuer, ClientId, "wrong-nonce", Now.AddMinutes(10));
        var badAud = SignToken(creds, Issuer, "other-app", Nonce, Now.AddMinutes(10));
        var expired = SignToken(creds, Issuer, ClientId, Nonce, Now.AddMinutes(-10));

        var r1 = await OidcClient.ValidateIdTokenAsync(badNonce, discovery, ClientId, Nonce, "preferred_username", Now);
        var r2 = await OidcClient.ValidateIdTokenAsync(badAud, discovery, ClientId, Nonce, "preferred_username", Now);
        var r3 = await OidcClient.ValidateIdTokenAsync(expired, discovery, ClientId, Nonce, "preferred_username", Now);

        await Assert.That(r1.FirstError.Code).IsEqualTo("oidc.nonce_mismatch");
        await Assert.That(r2.IsError).IsTrue();
        await Assert.That(r3.IsError).IsTrue();
    }

    private static OpenIdConnectConfiguration CreateDiscovery(SecurityKey signingKey)
    {
        var config = new OpenIdConnectConfiguration { Issuer = Issuer };
        config.SigningKeys.Add(signingKey);
        return config;
    }

    private static string SignToken(
        SigningCredentials credentials,
        string issuer,
        string audience,
        string nonce,
        DateTimeOffset expiresAt)
    {
        var handler = new JsonWebTokenHandler();
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            NotBefore = Now.AddMinutes(-30).UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["sub"] = "sub-1",
                ["preferred_username"] = "alice",
                ["email"] = "alice@example.com",
                ["email_verified"] = true,
                ["nonce"] = nonce,
            },
        };
        return handler.CreateToken(descriptor);
    }
}
