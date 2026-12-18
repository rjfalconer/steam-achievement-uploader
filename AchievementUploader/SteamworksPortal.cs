using System.Diagnostics;

namespace AchievementUploader.Services;

internal static class SteamworksPortal
{
    public static Uri AchievementsEditor(uint appId)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        return new Uri(FormattableString.Invariant($"https://partner.steamgames.com/apps/achievements/{appId}"));
    }

    public static void OpenAchievementsEditor(uint appId)
    {
        using var process = Process.Start(new ProcessStartInfo(AchievementsEditor(appId).AbsoluteUri) { UseShellExecute = true });
    }
}
