using System.Diagnostics;

namespace AchievementUploader.Services;

internal static class SteamworksPortal
{
    public static Uri AchievementsEditor(uint appId)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        return new Uri(FormattableString.Invariant($"https://partner.steamgames.com/apps/achievements/{appId}"));
    }

    internal static string HttpError(int status, uint appId) => status switch
    {
        401 => "Steamworks requires sign-in (HTTP 401).",
        403 => $"Steamworks denied access (HTTP 403). Check your permissions for AppID {appId}.",
        408 => "The Steamworks request timed out (HTTP 408). Try again later.",
        429 => "Too many requests to Steamworks (HTTP 429). Try again later.",
        >= 500 and < 600 => $"Steamworks is temporarily unavailable (HTTP {status}). Try again later.",
        _ => $"Unexpected Steamworks response (HTTP {status})."
    };

    public static void OpenAchievementsEditor(uint appId)
    {
        using var process = Process.Start(new ProcessStartInfo(AchievementsEditor(appId).AbsoluteUri) { UseShellExecute = true });
    }
}
