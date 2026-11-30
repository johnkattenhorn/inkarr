using System.Text;

namespace Inkarr.Features.Opds;

internal static class OpdsKeyCodec
{
    public static string EncodeRelativePath(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');
        var bytes = Encoding.UTF8.GetBytes(normalized);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static bool TryDecodeRelativePath(string key, out string relativePath)
    {
        relativePath = string.Empty;
        if (string.IsNullOrWhiteSpace(key) || key.Length > 1024)
        {
            return false;
        }

        var padded = key.Replace('-', '+').Replace('_', '/');
        var mod = padded.Length % 4;
        if (mod == 1)
        {
            return false;
        }

        if (mod > 0)
        {
            padded = padded.PadRight(padded.Length + (4 - mod), '=');
        }

        try
        {
            var bytes = Convert.FromBase64String(padded);
            var decoded = Encoding.UTF8.GetString(bytes);
            if (string.IsNullOrWhiteSpace(decoded) || decoded.Contains('\0', StringComparison.Ordinal))
            {
                return false;
            }

            relativePath = decoded;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
