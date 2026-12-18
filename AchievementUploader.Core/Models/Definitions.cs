namespace AchievementUploader.Models;

public sealed record StatDefinition(
    string ApiName, SteamAchievementPermission Permission, bool IncrementOnly, int? Min, int? Max,
    int Default, string DisplayName, string Type = "INT", bool Aggregated = false, int? MaxChange = null);

public sealed record AchievementDefinition(
    string ApiName, SteamAchievementPermission Permission, bool Spoiler, bool Archived, string SetId,
    string ProgressStat, double ProgressMin, double ProgressMax, string DisplayName, string Description);

public sealed record SteamworksDraft(
    uint AppId, int MaxAchievements, string[] SetIds, StatDefinition[] Stats, AchievementDefinition[] Achievements);
