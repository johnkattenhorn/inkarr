using System.Security.Cryptography;
using System.Text;

namespace Inkarr.Infrastructure.Security;

public sealed class RandomTokenGenerator : ITokenGenerator
{
    public string GenerateHexToken(int byteLength) =>
        Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(byteLength));

    public string GenerateOpaqueToken(int byteLength) =>
        Base64UrlEncode(RandomNumberGenerator.GetBytes(byteLength));

    public string ComputeSha256Hex(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public string ComputePkceS256Challenge(string codeVerifier) =>
        Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
