using System.Security.Cryptography;
using System.Text.Json;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

public sealed class DefinitionPlan
{
    private readonly List<string> _conflicts = [];

    public DefinitionPackage Desired { get; }
    public IReadOnlyList<string> Conflicts => _conflicts;
    public StatDefinition[] NewStats { get; }
    public AchievementDefinition[] NewAchievements { get; }
    public int Unchanged { get; }
    public int Preserved { get; }
    public string Fingerprint { get; }

    public DefinitionPlan(DefinitionPackage desired, SteamworksDraft current)
    {
        if (desired.AppId == 0 || desired.AppId != current.AppId)
        {
            throw new InvalidDataException($"AppID mismatch. Requested {desired.AppId}, received {current.AppId}.");
        }

        if (current.MaxAchievements <= 0)
        {
            throw new InvalidDataException("Missing Steamworks achievement limit.");
        }

        Desired = desired;
        var stats = Index(current.Stats, s => s.ApiName);
        var achievements = Index(current.Achievements, a => a.ApiName);
        var requestedStats = Index(desired.Stats, s => s.ApiName);
        var requestedAchievements = Index(desired.Achievements, a => a.ApiName);
        NewStats = Additions(requestedStats, stats);
        NewAchievements = Additions(requestedAchievements, achievements);
        var overlap = requestedStats.Count + requestedAchievements.Count - NewStats.Length - NewAchievements.Length;
        Preserved = stats.Count + achievements.Count - overlap;
        Unchanged = overlap - _conflicts.Count;

        if (achievements.Count + NewAchievements.Length > current.MaxAchievements)
        {
            _conflicts.Add($"Adding {NewAchievements.Length} to {achievements.Count} exceeds the limit of {current.MaxAchievements} achievements.");
        }

        foreach (var name in requestedStats.Keys.Intersect(achievements.Keys.Concat(requestedAchievements.Keys), StringComparer.OrdinalIgnoreCase)
            .Concat(requestedAchievements.Keys.Intersect(stats.Keys, StringComparer.OrdinalIgnoreCase)))
        {
            _conflicts.Add($"'{name}' is used by both a stat and an achievement.");
        }

        foreach (var achievement in desired.Achievements)
        {
            if (achievement.SetId != "" && !current.SetIds.Contains(achievement.SetId, StringComparer.Ordinal))
            {
                _conflicts.Add($"'{achievement.ApiName}' refers to unknown set {achievement.SetId} in AppID {desired.AppId}.");
            }

            if (achievement.ProgressStat == "")
            {
                continue;
            }

            var stat = requestedStats.GetValueOrDefault(achievement.ProgressStat) ?? stats.GetValueOrDefault(achievement.ProgressStat);
            if (stat is null || stat.ApiName != achievement.ProgressStat || stat.Type != "INT" ||
                stat.Permission != achievement.Permission || achievement.ProgressMin < stat.Min || achievement.ProgressMax > stat.Max ||
                !double.IsInteger(achievement.ProgressMin) || !double.IsInteger(achievement.ProgressMax) ||
                achievement.ProgressMin < int.MinValue || achievement.ProgressMax > int.MaxValue ||
                achievement.ProgressMin >= achievement.ProgressMax)
            {
                _conflicts.Add($"Check the INT stat, permission, and range for '{achievement.ApiName}' linked to '{achievement.ProgressStat}'.");
            }
        }

        Fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { desired, current })));
    }

    private static Dictionary<string, T> Index<T>(IEnumerable<T> entries, Func<T, string> key)
    {
        var result = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var name = key(entry);
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.Any(char.IsControl) || !result.TryAdd(name, entry))
            {
                throw new InvalidDataException("API names must be non-empty, trimmed, and unique even when ignoring case.");
            }
        }

        return result;
    }

    private T[] Additions<T>(Dictionary<string, T> requested, Dictionary<string, T> existing) where T : notnull
    {
        var additions = new List<T>();
        foreach (var (name, row) in requested)
        {
            if (!existing.TryGetValue(name, out var current))
            {
                additions.Add(row);
            }
            else if (!row.Equals(current))
            {
                _conflicts.Add($"'{name}' differs. Existing {current}. Requested {row}.");
            }
        }

        return additions.ToArray();
    }
}
