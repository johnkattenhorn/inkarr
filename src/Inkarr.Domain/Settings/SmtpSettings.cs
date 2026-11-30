using ErrorOr;

namespace Inkarr.Domain.Settings;

public sealed class SmtpSettings
{
    public const int SingletonId = 1;
    private static readonly string[] AllowedSecurityModes = ["StartTls", "SslOnConnect", "None"];

    private SmtpSettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public bool Enabled { get; private set; }
    public string Host { get; private set; } = string.Empty;
    public int Port { get; private set; } = 587;
    public string SecurityMode { get; private set; } = "StartTls";
    public string Username { get; private set; } = string.Empty;
    public string PasswordProtected { get; private set; } = string.Empty;
    public string FromAddress { get; private set; } = string.Empty;
    public string FromName { get; private set; } = "Inkarr";
    public int MaxAttachmentMb { get; private set; } = 45;
    public DateTimeOffset UpdatedAt { get; private set; }

    public static SmtpSettings CreateDefault(DateTimeOffset now) =>
        new() { Id = SingletonId, UpdatedAt = now };

    public static bool IsKindleCompatibleExtension(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        return string.Equals(ext, ".epub", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidEmailAddress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > 254 || ContainsHeaderBreakOrWhitespace(trimmed))
        {
            return false;
        }

        var at = trimmed.IndexOf('@', StringComparison.Ordinal);
        return at > 0
            && at == trimmed.LastIndexOf('@')
            && at < trimmed.Length - 2
            && trimmed[(at + 1)..].Contains('.', StringComparison.Ordinal);
    }

    public ErrorOr<Success> Update(
        bool enabled,
        string host,
        int port,
        string securityMode,
        string username,
        string? protectedPassword,
        string fromAddress,
        string fromName,
        int maxAttachmentMb,
        DateTimeOffset now)
    {
        var cleanHost = host.Trim();
        var cleanFrom = fromAddress.Trim();
        var cleanName = SanitizeSingleLine(fromName, "Inkarr");
        var matchedMode = AllowedSecurityModes.FirstOrDefault(m =>
            string.Equals(m, securityMode.Trim(), StringComparison.OrdinalIgnoreCase));

        if (matchedMode is null)
        {
            return Error.Validation("smtp.invalid_security", "Security mode must be StartTls, SslOnConnect, or None.");
        }

        if (port is < 1 or > 65535)
        {
            return Error.Validation("smtp.invalid_port", "SMTP port must be between 1 and 65535.");
        }

        if (maxAttachmentMb is < 1 or > 50)
        {
            return Error.Validation("smtp.invalid_max_size", "Max attachment size must be between 1 and 50 MB.");
        }

        if (host.Any(static ch => char.IsControl(ch)) || ContainsHeaderBreakOrWhitespace(cleanHost))
        {
            return Error.Validation("smtp.invalid_host", "SMTP host cannot contain whitespace or control characters.");
        }

        if (enabled)
        {
            if (string.IsNullOrEmpty(cleanHost))
            {
                return Error.Validation("smtp.host_required", "SMTP host is required when email delivery is enabled.");
            }

            if (!IsValidEmailAddress(cleanFrom))
            {
                return Error.Validation("smtp.invalid_from", "A valid From email address is required when SMTP is enabled.");
            }
        }
        else if (!string.IsNullOrEmpty(cleanFrom) && !IsValidEmailAddress(cleanFrom))
        {
            return Error.Validation("smtp.invalid_from", "From email address is invalid.");
        }

        Enabled = enabled;
        Host = cleanHost;
        Port = port;
        SecurityMode = matchedMode;
        Username = SanitizeSingleLine(username, string.Empty);
        if (protectedPassword is not null)
        {
            PasswordProtected = protectedPassword;
        }

        FromAddress = cleanFrom;
        FromName = cleanName;
        MaxAttachmentMb = maxAttachmentMb;
        UpdatedAt = now;
        return Result.Success;
    }

    private static bool ContainsHeaderBreakOrWhitespace(string value) =>
        value.Any(static ch => char.IsWhiteSpace(ch) || char.IsControl(ch));

    private static string SanitizeSingleLine(string value, string fallback)
    {
        var cleaned = new string([.. value.Trim().Where(static ch => !char.IsControl(ch))]).Trim();
        return cleaned.Length == 0 ? fallback : cleaned;
    }
}
