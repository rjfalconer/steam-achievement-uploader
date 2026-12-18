namespace AchievementUploader.Services;

internal static class AchievementIconNames
{
    internal const string AchievedSuffix = "_achieved";
    internal const string UnachievedSuffix = "_unachieved";
    internal const string SteamworksAchievedSuffix = "_ACHIEVED";
    internal const string SteamworksUnachievedSuffix = "_UNACHIEVED";

    public static bool IsValid(string id)
    {
        return !string.IsNullOrWhiteSpace(id) &&
            id.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) == -1 &&
            !id.Any(char.IsControl);
    }
}
