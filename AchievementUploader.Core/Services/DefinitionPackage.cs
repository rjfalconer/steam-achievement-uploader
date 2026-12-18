using System.Globalization;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

public sealed record DefinitionPackage(uint AppId, StatDefinition[] Stats, AchievementDefinition[] Achievements)
{
    // The compact CSV supplies English text and visibility. Optional fields left out
    // by the author must not reset an existing achievement to defaults.
    public static DefinitionPackage FromCsv(SteamworksDraft draft, IReadOnlyList<Achievement> rows,
        SteamAchievementPermission? permission = null)
    {
        var current = draft.Achievements.ToDictionary(a => a.ApiName, StringComparer.Ordinal);
        return new(draft.AppId, [], rows.Select(row =>
        {
            var old = current.GetValueOrDefault(row.Id);
            var progress = !string.IsNullOrEmpty(row.LinkedStat);
            return new AchievementDefinition(row.Id, permission ?? old?.Permission ?? SteamAchievementPermission.Client,
                row.Hidden, old?.Archived ?? false, row.SteamSetId ?? old?.SetId ?? "",
                progress ? row.LinkedStat! : old?.ProgressStat ?? "",
                progress ? row.MinStatValue : old?.ProgressMin ?? 0,
                progress ? row.MaxStatValue : old?.ProgressMax ?? 0, row.DisplayName, row.Description);
        }).ToArray());
    }

    public static DefinitionPackage Read(uint appId, string directory, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        var prefix = appId.ToString(CultureInfo.InvariantCulture);
        var stats = prefix + "-stats.csv";
        var definitions = prefix + SteamworksCsv.DefinitionsSuffix;
        var localisation = prefix + SteamworksCsv.LocalisationSuffix;
        var files = Directory.EnumerateFiles(directory).Select(Path.GetFileName).ToHashSet();
        foreach (var file in files)
        {
            if (file != stats && file != definitions && file != localisation)
            {
                throw new InvalidDataException($"Unexpected file '{file}'. Use only definition CSVs for AppID {appId}.");
            }
        }

        if (files.Contains(definitions) != files.Contains(localisation))
        {
            throw new InvalidDataException("Supply achievement definitions and English localisation together.");
        }

        byte[] ReadFile(string file) => File.ReadAllBytes(Path.Combine(directory, file));
        var statistics = files.Contains(stats) ? ReadStats(ReadFile(stats), cancellationToken) : [];
        var achievements = new List<AchievementDefinition>();
        if (files.Contains(definitions))
        {
            var rows = SteamworksCsv.ReadDefinitions(ReadFile(definitions), cancellationToken);
            var text = SteamworksCsv.ReadLocalisation(ReadFile(localisation),
                rows.Select(row => row.ApiName).ToArray(), cancellationToken, englishOnly: true);
            foreach (var row in rows)
            {
                if (!text.TryGetValue((row.ApiName, "name"), out var name) || string.IsNullOrWhiteSpace(name) ||
                    !text.TryGetValue((row.ApiName, "description"), out var description))
                {
                    throw new InvalidDataException($"Missing name or description row for '{row.ApiName}'.");
                }

                achievements.Add(row with { DisplayName = name, Description = description });
            }
        }

        if (statistics.Length + achievements.Count == 0)
        {
            throw new InvalidDataException($"No definitions found for AppID {appId}.");
        }

        return new(appId, statistics, achievements.ToArray());
    }

    private static StatDefinition[] ReadStats(byte[] input, CancellationToken cancellationToken)
    {
        using var csv = SteamworksCsv.Open(input);
        if (!csv.Headers.SequenceEqual(["api_name", "permission", "increment_only", "min", "max", "default", "display_name"]))
        {
            throw new InvalidDataException("Expected api_name,permission,increment_only,min,max,default,display_name.");
        }

        var stats = new List<StatDefinition>();
        var names = new HashSet<string>(DefinitionRules.NameComparer);
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = csv.GetString(0);
            DefinitionRules.AddName(names, name);
            if (!Enum.GetNames<SteamAchievementPermission>().Contains(csv.GetString(1)) ||
                !bool.TryParse(csv.GetString(2), out var incrementOnly) ||
                !int.TryParse(csv.GetString(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var min) ||
                !int.TryParse(csv.GetString(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out var initial))
            {
                throw new InvalidDataException($"Check permission, increment_only, min, and default for INT stat '{name}'.");
            }

            int? max = null;
            if (csv.GetString(4) is { Length: > 0 } value)
            {
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit))
                {
                    throw new InvalidDataException($"Invalid maximum for INT stat '{name}'.");
                }

                max = limit;
            }

            if (min > initial || initial > max)
            {
                throw new InvalidDataException($"The default for '{name}' must be in range.");
            }

            stats.Add(new(name, Enum.Parse<SteamAchievementPermission>(csv.GetString(1)),
                incrementOnly, min, max, initial, csv.GetString(6)));
        }

        return stats.ToArray();
    }
}
