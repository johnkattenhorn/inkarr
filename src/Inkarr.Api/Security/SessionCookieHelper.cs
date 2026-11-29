using Inkarr.Features.Auth;

namespace Inkarr.Api.Security;

internal static class SessionCookieHelper
{
    public const string CookieName = "inkarr_session";
    private const string CurrentUserKey = "Inkarr.CurrentUser";

    public static void SetCurrentUser(HttpContext context, UserSummary user) =>
        context.Items[CurrentUserKey] = user;

    public static UserSummary? GetCurrentUser(HttpContext context) =>
        context.Items.TryGetValue(CurrentUserKey, out var value) ? value as UserSummary : null;

    public static string? ReadSessionToken(HttpContext context) =>
        context.Request.Cookies.TryGetValue(CookieName, out var token) && !string.IsNullOrWhiteSpace(token)
            ? token
            : null;

    public static void WriteSessionCookie(HttpContext context, string rawToken)
    {
        context.Response.Cookies.Append(CookieName, rawToken, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps,
            Path = "/",
            MaxAge = SetupOwner.SessionLifetime,
            IsEssential = true,
        });
    }

    public static void ClearSessionCookie(HttpContext context)
    {
        context.Response.Cookies.Delete(CookieName, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps,
            Path = "/",
        });
    }

    public static string GetClientIp(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
