using Inkarr.Domain.Books;
using Inkarr.Domain.Users;

namespace Inkarr.Features.Auth;

public sealed record UserSummary(
    UserId Id,
    string Username,
    string? Email,
    string Role,
    bool IsAdmin,
    bool CanRequest,
    bool AutoApprove,
    bool ManageRequests,
    EbookFormat PreferredFormat,
    bool IsDisabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt)
{
    public static UserSummary From(User user) => new(
        user.Id,
        user.Username,
        user.Email,
        user.Role.ToString(),
        user.IsAdmin,
        user.EffectiveCanRequest,
        user.EffectiveAutoApprove,
        user.EffectiveManageRequests,
        user.PreferredFormat,
        user.IsDisabled,
        user.CreatedAt,
        user.LastLoginAt);
}
