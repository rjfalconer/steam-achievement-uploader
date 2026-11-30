using System.Globalization;
using AchievementUploader.Models;
using CsvHelper;

namespace AchievementUploader.Services;

public static class SteamworksBulkExport
{
    private static readonly string[] IconExtensions = [".png", ".jpg", ".jpeg"];

    public static void Write(
        uint appId, IReadOnlyCollection<Achievement> achievements, string outputDirectory,
        bool generateUnachieved = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        Validate(achievements, generateUnachieved);
        var prefix = appId.ToString(CultureInfo.InvariantCulture);
        WritePackage(achievements, outputDirectory, generateUnachieved, cancellationToken, export =>
        {
            using var definitions = CsvWriter.Create(File.Create(Path.Combine(export, prefix + SteamworksCsv.DefinitionsSuffix)));
            using var localisation = CsvWriter.Create(File.Create(Path.Combine(export, prefix + SteamworksCsv.LocalisationSuffix)));
            WriteRow(definitions, SteamworksCsv.DefinitionHeaders.ToArray());
            WriteRow(localisation, SteamworksCsv.LocalisationHeaders.ToArray());
            foreach (var achievement in achievements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var tracksProgress = !string.IsNullOrWhiteSpace(achievement.LinkedStat);
                WriteRow(definitions, achievement.Id, achievement.SteamSetId, achievement.Permission.ToString(),
                    FormatBoolean(achievement.Hidden), FormatBoolean(achievement.Archived), tracksProgress ? achievement.LinkedStat : null,
                    tracksProgress ? achievement.MinStatValue.ToString(CultureInfo.InvariantCulture) : "0",
                    tracksProgress ? achievement.MaxStatValue.ToString(CultureInfo.InvariantCulture) : "0");
                WriteRow(localisation, achievement.Id, "name", achievement.DisplayName);
                WriteRow(localisation, achievement.Id, "description", achievement.Description);
            }
        });
    }

    public static int WriteNative(
        uint appId, string definitionsPath, string outputDirectory,
        string? localisationPath = null, string? setLocalisationPath = null,
        string? imagesDirectory = null, bool generateUnachieved = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        var definitions = File.ReadAllBytes(definitionsPath);
        var definitionNames = SteamworksCsv.ReadDefinitionNames(definitions, cancellationToken);
        var localisation = localisationPath is null ? null : File.ReadAllBytes(localisationPath);
        var setLocalisation = setLocalisationPath is null ? null : File.ReadAllBytes(setLocalisationPath);

        if (localisation is not null)
        {
            SteamworksCsv.ValidateLocalisation(localisation, definitionNames, cancellationToken);
        }

        if (setLocalisation is not null)
        {
            SteamworksCsv.ValidateSetLocalisation(setLocalisation, cancellationToken);
        }

        var achievements = definitionNames.Select(name => new Achievement { Id = name }).ToArray();
        if (imagesDirectory is not null)
        {
            AssignIcons(achievements, imagesDirectory, cancellationToken);
        }

        Validate(achievements, generateUnachieved);
        var prefix = appId.ToString(CultureInfo.InvariantCulture);
        WritePackage(achievements, outputDirectory, generateUnachieved, cancellationToken, export =>
        {
            File.WriteAllBytes(Path.Combine(export, prefix + SteamworksCsv.DefinitionsSuffix), definitions);
            if (localisation is not null)
            {
                File.WriteAllBytes(Path.Combine(export, prefix + SteamworksCsv.LocalisationSuffix), localisation);
            }

            if (setLocalisation is not null)
            {
                File.WriteAllBytes(Path.Combine(export, prefix + SteamworksCsv.SetLocalisationSuffix), setLocalisation);
            }
        });
        return achievements.Length;
    }

    public static void AssignIcons(IEnumerable<Achievement> achievements, string folder, CancellationToken cancellationToken = default)
    {
        var files = Directory.Exists(folder) ? Directory.EnumerateFiles(folder) : [];
        var filesByStem = files.ToLookup(Path.GetFileNameWithoutExtension, StringComparer.Ordinal);
        var sourceFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var achievement in achievements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = achievement.Id;
            if (!AchievementIconNames.IsValid(id))
            {
                throw new InvalidDataException($"The API name '{id}' cannot be used as an icon filename.");
            }

            achievement.IconPath = FindIcon(folder, filesByStem, id + AchievementIconNames.SteamworksAchievedSuffix) ??
                FindIcon(folder, filesByStem, id);
            achievement.UnachievedIconPath = FindIcon(folder, filesByStem, id + AchievementIconNames.SteamworksUnachievedSuffix) ??
                FindIcon(folder, filesByStem, id + AchievementIconNames.UnachievedSuffix);
            foreach (var source in new[] { achievement.IconPath, achievement.UnachievedIconPath })
            {
                if (source is not null && !sourceFiles.Add(source))
                {
                    throw new InvalidDataException(
                        $"Icon '{Path.GetFileName(source)}' matches more than one achievement. Use distinct files with the Steamworks suffixes.");
                }
            }
        }
    }

    private static void WritePackage(
        IReadOnlyCollection<Achievement> achievements, string outputDirectory, bool generateUnachieved,
        CancellationToken cancellationToken, Action<string> writeCsvFiles)
    {
        cancellationToken.ThrowIfCancellationRequested();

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
            writeCsvFiles(export);
            foreach (var achievement in achievements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteIcons(achievement, export, generateUnachieved);
            }

            cancellationToken.ThrowIfCancellationRequested();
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

    private static string? FindIcon(string folder, ILookup<string?, string> filesByStem, string stem)
    {
        foreach (var extension in IconExtensions)
        {
            var path = Path.Combine(folder, stem + extension);
            if (File.Exists(path))
            {
                return path;
            }

            var matches = filesByStem[stem]
                .Where(file => extension.Equals(Path.GetExtension(file), StringComparison.OrdinalIgnoreCase))
                .Take(2)
                .ToArray();
            if (matches.Length > 1)
            {
                throw new InvalidDataException($"More than one icon matches '{stem}{extension}'. Keep a single file for that icon.");
            }

            if (matches.Length == 1)
            {
                return matches[0];
            }
        }

        return null;
    }

    private static void Validate(IReadOnlyCollection<Achievement> achievements, bool generateUnachieved)
    {
        if (achievements.Count == 0)
        {
            throw new InvalidDataException("Add at least one achievement before exporting.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var iconNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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

            if (achievement.SteamSetId is { Length: > 0 } setId && !SteamworksCsv.TryReadSetId(setId, out _))
            {
                throw new InvalidDataException($"The setid for '{achievement.Id}' must be blank or a positive set ID.");
            }

            var hasAchieved = achievement.IconPath is not null;
            var hasUnachieved = achievement.UnachievedIconPath is not null || (generateUnachieved && hasAchieved);
            if (((hasAchieved || hasUnachieved) && !AchievementIconNames.IsValid(achievement.Id)) ||
                (hasAchieved && !iconNames.Add($"{achievement.Id}{AchievementIconNames.SteamworksAchievedSuffix}.png")) ||
                (hasUnachieved && !iconNames.Add($"{achievement.Id}{AchievementIconNames.SteamworksUnachievedSuffix}.png")))
            {
                throw new InvalidDataException($"The API name '{achievement.Id}' cannot be used as a unique icon filename.");
            }
        }
    }

    private static void WriteIcons(Achievement achievement, string export, bool generateUnachieved)
    {
        if (achievement.IconPath is null && achievement.UnachievedIconPath is null)
        {
            return;
        }

        var achieved = Path.Combine(export, $"{achievement.Id}{AchievementIconNames.SteamworksAchievedSuffix}.png");
        var unachieved = Path.Combine(export, $"{achievement.Id}{AchievementIconNames.SteamworksUnachievedSuffix}.png");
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
