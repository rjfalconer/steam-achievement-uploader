using System.Globalization;

namespace AchievementUploader.Services;

internal static class DefinitionRules
{
    internal static readonly StringComparer NameComparer = StringComparer.OrdinalIgnoreCase;

    internal static void AddName(HashSet<string> names, string name)
        => ValidateName(name, names.Add(name));

    internal static void ValidateName(string name, bool unique)
    {
        if (!unique || string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.Any(char.IsControl))
        {
            throw new InvalidDataException("Use a nonempty, trimmed, unique API name for each row, even when ignoring case.");
        }
    }

    internal static void CheckAppFile(uint appId, string path)
    {
        var file = Path.GetFileName(path);
        var dash = file.IndexOf('-');
        if (dash > 0 && file[..dash].All(char.IsAsciiDigit) &&
            file[dash..].ToLowerInvariant() is (SteamworksCsv.DefinitionsSuffix or SteamworksCsv.LocalisationSuffix
                or SteamworksCsv.SetLocalisationSuffix or "-stats.csv") &&
            file[..dash] != appId.ToString(CultureInfo.InvariantCulture))
        {
            throw new InvalidDataException($"'{file}' belongs to a different AppID. Check the destination and its set IDs before migrating.");
        }
    }
}
