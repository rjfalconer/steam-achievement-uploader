namespace AchievementUploader.Services;

public static class AchievementIconNames
{
    private const string UnachievedSuffix = "_unachieved";

    public static string UnachievedJpeg(string stem) => $"{stem}{UnachievedSuffix}.jpg";

    public static bool IsUnachieved(string fileName) =>
        fileName.Contains(UnachievedSuffix, StringComparison.OrdinalIgnoreCase);

    internal static string StagingFileName(string extension) =>
        $".{Guid.NewGuid():N}{UnachievedSuffix}{extension}";

    public static bool IsValid(string id)
    {
        return !string.IsNullOrWhiteSpace(id) &&
            id.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) == -1 &&
            !id.Any(char.IsControl);
    }
}
