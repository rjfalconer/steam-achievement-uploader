namespace AchievementUploader.Services;

internal static class AchievementIconNames
{
    public static bool IsValid(string id)
    {
        return !string.IsNullOrWhiteSpace(id) &&
            id is not "." and not ".." &&
            !id.EndsWith('.') && !id.EndsWith(' ') &&
            id.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) == -1 &&
            !id.Any(char.IsControl);
    }
}
