using System.Globalization;
using AchievementUploader.Models;
using CsvHelper;

namespace AchievementUploader.Services;

public static class SteamworksBulkExport
{
    public static void Write(
        uint appId, IReadOnlyCollection<Achievement> achievements, string outputDirectory,
        bool generateUnachieved = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        Validate(achievements);

        var destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            throw new IOException("Choose a new output folder for the Steamworks files.");
        }

        var parent = Path.GetDirectoryName(destination) ?? throw new IOException("Choose an output folder with a parent.");
        Directory.CreateDirectory(parent);

        // Stage beside the destination so the final move stays on the same filesystem.
        var export = Path.Combine(parent, $".steamworks-{Guid.NewGuid():N}");
        Directory.CreateDirectory(export);
        try
        {
            var prefix = appId.ToString(CultureInfo.InvariantCulture);
            using (var definitions = CsvWriter.Create(File.Create(Path.Combine(export, $"{prefix}-achievements-definitions.csv"))))
            using (var localisation = CsvWriter.Create(File.Create(Path.Combine(export, $"{prefix}-achievements-localisation.csv"))))
            {
                WriteRow(definitions, "api_name", "setid", "permission", "spoiler", "archived",
                    "progress_stat_name", "progress_stat_min", "progress_stat_max");
                WriteRow(localisation, "api_name", "field", "english");
                foreach (var achievement in achievements)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var tracksProgress = !string.IsNullOrWhiteSpace(achievement.LinkedStat);
                    WriteRow(definitions, achievement.Id, achievement.SteamSetId, achievement.Permission.ToString(),
                        FormatBoolean(achievement.Hidden), FormatBoolean(achievement.Archived), tracksProgress ? achievement.LinkedStat : null,
                        tracksProgress ? achievement.MinStatValue.ToString(CultureInfo.InvariantCulture) : null,
                        tracksProgress ? achievement.MaxStatValue.ToString(CultureInfo.InvariantCulture) : null);
                    WriteRow(localisation, achievement.Id, "name", achievement.DisplayName);
                    WriteRow(localisation, achievement.Id, "description", achievement.Description);
                    WriteIcons(achievement, export, generateUnachieved);
                }
            }

            Directory.Move(export, destination);
        }
        finally
        {
            if (Directory.Exists(export))
            {
                foreach (var file in Directory.EnumerateFiles(export))
                {
                    File.Delete(file);
                }

                Directory.Delete(export);
            }
        }
    }

    public static void AssignIcons(Achievement achievement, string folder)
    {
        if (!AchievementIconNames.IsValid(achievement.Id))
        {
            throw new InvalidDataException($"The API name '{achievement.Id}' cannot be used as an icon filename.");
        }

        achievement.IconPath = FindIcon(folder, achievement.Id);
        achievement.UnachievedIconPath = FindIcon(folder, $"{achievement.Id}_unachieved");
    }

    private static string? FindIcon(string folder, string fileName)
    {
        foreach (var extension in new[] { ".png", ".jpg", ".jpeg" })
        {
            var path = Path.Combine(folder, fileName + extension);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static void Validate(IReadOnlyCollection<Achievement> achievements)
    {
        if (achievements.Count == 0)
        {
            throw new InvalidDataException("Add at least one achievement before exporting.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var achievement in achievements)
        {
            if (string.IsNullOrWhiteSpace(achievement.Id) || !names.Add(achievement.Id))
            {
                throw new InvalidDataException("Each achievement must have a nonempty, unique API name.");
            }

            if (!Enum.IsDefined(achievement.Permission) ||
                (!string.IsNullOrWhiteSpace(achievement.LinkedStat) && achievement.MinStatValue >= achievement.MaxStatValue))
            {
                throw new InvalidDataException($"Check permission and progress range for '{achievement.Id}'.");
            }

            if ((achievement.IconPath is not null || achievement.UnachievedIconPath is not null) &&
                !AchievementIconNames.IsValid(achievement.Id))
            {
                throw new InvalidDataException($"The API name '{achievement.Id}' cannot be used as an icon filename.");
            }
        }
    }

    private static void WriteIcons(Achievement achievement, string export, bool generateUnachieved)
    {
        if (achievement.IconPath is null && achievement.UnachievedIconPath is null)
        {
            return;
        }

        var achieved = Path.Combine(export, $"{achievement.Id}_ACHIEVED.png");
        var unachieved = Path.Combine(export, $"{achievement.Id}_UNACHIEVED.png");
        if (achievement.IconPath is not null)
        {
            AchievementIcons.WriteSteamworksPng(achievement.IconPath, achieved);
        }

        if (achievement.UnachievedIconPath is not null)
        {
            AchievementIcons.WriteSteamworksPng(achievement.UnachievedIconPath, unachieved);
        }
        else if (generateUnachieved && achievement.IconPath is not null)
        {
            AchievementIcons.GenerateUnachieved(achieved, unachieved);
        }
    }

    private static void WriteRow(CsvWriter writer, params string?[] fields)
    {
        foreach (var field in fields)
        {
            writer.WriteField(field ?? string.Empty);
        }

        writer.EndRecord();
    }

    private static string FormatBoolean(bool value) => value ? "true" : "false";
}
