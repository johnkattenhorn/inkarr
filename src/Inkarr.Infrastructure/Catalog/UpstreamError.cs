using ErrorOr;

namespace Inkarr.Infrastructure.Catalog;

public static class UpstreamError
{
    public static Error Transient(string code, string description) =>
        Error.Failure(code, description, new Dictionary<string, object>(StringComparer.Ordinal) { ["kind"] = "transient" });

    public static Error AuthExpired(string code, string description) =>
        Error.Failure(code, description, new Dictionary<string, object>(StringComparer.Ordinal) { ["kind"] = "auth_expired" });

    public static Error Permanent(string code, string description) =>
        Error.Failure(code, description, new Dictionary<string, object>(StringComparer.Ordinal) { ["kind"] = "permanent" });
}
