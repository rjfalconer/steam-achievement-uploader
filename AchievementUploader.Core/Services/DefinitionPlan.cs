using AchievementUploader.Models;

namespace AchievementUploader.Services;

public sealed record AchievementUpdate(AchievementDefinition Before, AchievementDefinition After);

public sealed class DefinitionPlan
{
    private readonly List<string> _conflicts = [];

    public DefinitionPackage Desired { get; }
    public IReadOnlyList<string> Conflicts => _conflicts;
    public StatDefinition[] NewStats { get; }
    public AchievementDefinition[] NewAchievements { get; }
    public IReadOnlyList<AchievementUpdate> Updates { get; }
    public int Unchanged { get; }
    public int Preserved { get; }
    public string Fingerprint { get; }

    internal SteamworksDraft Current { get; }
    internal EditorState? Editor { get; }
    internal IconUpload[] Icons { get; }
    internal bool HasChanges => NewStats.Length + NewAchievements.Length + Updates.Count + Icons.Length != 0;

    public DefinitionPlan(DefinitionPackage desired, SteamworksDraft current, bool update = false)
        : this(desired, current, update, [], null) { }

    internal DefinitionPlan(DefinitionPackage desired, EditorState editor, bool update = false, IconUpload[]? icons = null)
        : this(desired, editor.Draft, update, icons ?? [], editor) { }

    internal DefinitionPlan(DefinitionPackage desired, SteamworksDraft current, bool update, IconUpload[] icons, EditorState? editor = null)
    {
        Current = current;
        Editor = editor;
        Icons = icons;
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
        NewStats = Compare(requestedStats, stats, (before, after) =>
            _conflicts.Add($"Stat '{after.ApiName}' differs. Existing {before}. Requested {after}."));
        var updates = new List<AchievementUpdate>();
        NewAchievements = Compare(requestedAchievements, achievements, (before, after) =>
        {
            if (before.ApiName != after.ApiName)
                _conflicts.Add($"'{after.ApiName}' differs only in case from '{before.ApiName}'. Use the existing spelling.");
            else if (update)
                updates.Add(new(before, after));
            else
                _conflicts.Add($"Achievement '{after.ApiName}' differs. Use --update to review edits.");
        });
        Updates = updates;
        var overlap = requestedStats.Count + requestedAchievements.Count - NewStats.Length - NewAchievements.Length;
        Preserved = stats.Count + achievements.Count - overlap;
        Unchanged = overlap - _conflicts.Count - Updates.Count;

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

        foreach (var icon in icons)
        {
            if (!requestedAchievements.ContainsKey(icon.ApiName))
                _conflicts.Add($"No definition for the icon '{icon.FileName}'.");
            else if (achievements.ContainsKey(icon.ApiName) && !update)
                _conflicts.Add($"Review --update before uploading icons for existing achievement '{icon.ApiName}'.");
        }

        if (editor is not null)
        {
            foreach (var change in Updates)
                editor.EditableBit(editor.Slots[change.Before.ApiName]);
        }

        Fingerprint = ReviewHash.Of(new { desired, current, update, icons, schema = editor?.Source });
    }

    private static Dictionary<string, T> Index<T>(IEnumerable<T> entries, Func<T, string> key)
    {
        var result = new Dictionary<string, T>(DefinitionRules.NameComparer);
        foreach (var entry in entries)
        {
            var name = key(entry);
            DefinitionRules.ValidateName(name, result.TryAdd(name, entry));
        }

        return result;
    }

    private static T[] Compare<T>(Dictionary<string, T> requested, Dictionary<string, T> existing,
        Action<T, T> onDifference) where T : notnull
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
                onDifference(current, row);
            }
        }

        return additions.ToArray();
    }
}
