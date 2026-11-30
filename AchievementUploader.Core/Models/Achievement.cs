namespace AchievementUploader.Models;

public class Achievement
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool Hidden { get; set; }
    public string? IconPath { get; set; }
    public string? UnachievedIconPath { get; set; }
    public string? LinkedStat { get; set; }
    public int MinStatValue { get; set; }
    public int MaxStatValue { get; set; } = 1;
}
