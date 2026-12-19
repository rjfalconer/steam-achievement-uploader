namespace AchievementUploader.Models;

public class SteamSession
{
    public string SessionId { get; init; } = string.Empty;
    public string SteamLoginSecure { get; init; } = string.Empty;
    public string AppId { get; init; } = string.Empty;
}
