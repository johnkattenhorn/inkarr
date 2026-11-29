namespace Inkarr.Infrastructure.Security;

public interface ITokenGenerator
{
    string GenerateHexToken(int byteLength);
    string GenerateOpaqueToken(int byteLength);
    string ComputeSha256Hex(string token);
    string ComputePkceS256Challenge(string codeVerifier);
}
