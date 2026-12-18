using System.Globalization;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

internal static class PortalSession
{
    internal static SteamSession FromEnvironment(uint appId) => Create(appId,
        Environment.GetEnvironmentVariable("SAU_SESSION_ID"), Environment.GetEnvironmentVariable("SAU_STEAM_LOGIN_SECURE"),
        "Set SAU_SESSION_ID and SAU_STEAM_LOGIN_SECURE, use --use-login, or supply --current for an offline dry run.");

    internal static SteamSession ForUpload(uint appId, bool useLogin, string? id, string? secure)
    {
        if (useLogin && (id is not null || secure is not null))
        {
            throw new ArgumentException("Choose either --use-login or the two session options.");
        }

        return useLogin ? Load(appId) : Create(appId, id, secure,
            "Use --use-login or provide both --session-id and --steam-login-secure.", encoded: false);
    }

    internal static SteamSession Create(uint appId, string? id, string? secure, string error, bool encoded = true)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        if (encoded && secure is not null)
        {
            secure = Uri.UnescapeDataString(secure);
        }

        static bool Invalid(string value) => value.Length == 0 ||
            value.Any(c => c is <= ' ' or >= '\x7f' or ';' or ',' or '"' or '\\');

        if (id is null || secure is null || Invalid(id) || Invalid(secure))
        {
            throw new InvalidOperationException(error);
        }

        return new SteamSession
        {
            AppId = appId.ToString(CultureInfo.InvariantCulture),
            SessionId = id,
            SteamLoginSecure = secure
        };
    }

    internal static SteamSession Load(uint appId)
    {
#if WINDOWS
        return new WindowsSessionStore().Read(appId);
#else
        throw new PlatformNotSupportedException("Saved Steamworks sign-in requires Windows. Use session credentials or an offline command.");
#endif
    }
}
