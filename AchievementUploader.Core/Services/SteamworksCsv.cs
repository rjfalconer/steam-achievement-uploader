using System.Globalization;
using AchievementUploader.Models;
using CsvHelper;

namespace AchievementUploader.Services;

internal static class SteamworksCsv
{
    internal const string DefinitionsSuffix = "-achievements-definitions.csv";
    internal const string LocalisationSuffix = "-achievements-localisation.csv";
    internal const string SetLocalisationSuffix = "-achievement-sets-localisation.csv";

    internal static IReadOnlyList<string> DefinitionHeaders { get; } =
    [
        "api_name (required, unique; the name your game passes to the API)",
        "setid (optional; the id of a set that already exists)",
        "permission (one of Client, GameServer, OfficialGameServer)",
        "spoiler (true or false)",
        "archived (true or false)",
        "progress_stat_name (optional; the name of a stat that already exists, blank for no progress bar)",
        "progress_stat_min (number, no lower than the stat's own min)",
        "progress_stat_max (number, above min and no higher than the stat's own max)",
    ];

    internal static IReadOnlyList<string> LocalisationHeaders { get; } =
    [
        "api_name (required; must match an api_name from the definitions CSV)",
        "field (name or description)",
        "english",
    ];

    internal static List<string> ReadDefinitionNames(byte[] input, CancellationToken cancellationToken) =>
        ReadDefinitions(input, cancellationToken).Select(row => row.ApiName).ToList();

    internal static List<AchievementDefinition> ReadDefinitions(byte[] input, CancellationToken cancellationToken)
    {
        using var csv = Open(input);
        if (!csv.Headers.Select(ColumnName).SequenceEqual(DefinitionHeaders.Select(ColumnName)))
        {
            throw new InvalidDataException("Expected the eight columns from the Steamworks achievement definitions export.");
        }

        var definitions = new List<AchievementDefinition>();
        var names = new HashSet<string>(DefinitionRules.NameComparer);
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = csv.GetString(0);
            DefinitionRules.AddName(names, name);

            var setId = csv.GetString(1);
            if (setId.Length > 0 && !TryReadSetId(setId, out _))
            {
                throw new InvalidDataException($"The setid for '{name}' must be blank or a positive set ID.");
            }

            if (csv.GetString(2) is not (nameof(SteamAchievementPermission.Client) or
                nameof(SteamAchievementPermission.GameServer) or nameof(SteamAchievementPermission.OfficialGameServer)))
            {
                throw new InvalidDataException($"Invalid permission for '{name}'.");
            }

            if (!bool.TryParse(csv.GetString(3), out var spoiler) || !bool.TryParse(csv.GetString(4), out var archived))
            {
                throw new InvalidDataException($"The spoiler and archived values for '{name}' must be true or false.");
            }

            var stat = csv.GetString(5);
            if (stat.Trim() != stat || stat.Any(char.IsControl))
            {
                throw new InvalidDataException($"Invalid progress stat name for '{name}'.");
            }

            double min = 0, max = 0;
            if (!string.IsNullOrWhiteSpace(stat) &&
                (!TryProgressValue(csv.GetString(6), out min) ||
                 !TryProgressValue(csv.GetString(7), out max) || min >= max))
            {
                throw new InvalidDataException($"The progress range for '{name}' must contain two numbers with max greater than min.");
            }

            definitions.Add(new(name, Enum.Parse<SteamAchievementPermission>(csv.GetString(2)),
                spoiler, archived, setId, stat, min, max, "", ""));
        }

        return definitions;
    }

    internal static Dictionary<(string, string), string> ReadLocalisation(byte[] input,
        IReadOnlyCollection<string> definitionNames, CancellationToken cancellationToken, bool englishOnly = false)
    {
        using var csv = Open(input);
        var headers = LocalisationColumns(csv, "api_name", "field");
        if (headers.Length <= 2)
        {
            throw new InvalidDataException("The Steamworks achievement localisation CSV needs at least one language column.");
        }

        if (englishOnly && (headers.Length != 3 || headers[2] != "english"))
        {
            throw new InvalidDataException("Sync requires English localisation. Import multilingual files in Steamworks.");
        }

        var names = definitionNames.ToHashSet(StringComparer.Ordinal);
        var fields = new Dictionary<(string, string), string>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = csv.GetString(0);
            var field = csv.GetString(1);
            if (!names.Contains(name))
            {
                throw new InvalidDataException($"Localisation for '{name}' has no matching definition. Include that definition in the import.");
            }

            if (field is not ("name" or "description") || !fields.TryAdd((name, field), csv.GetString(2)))
            {
                throw new InvalidDataException($"Expected a unique name or description localisation row for '{name}'.");
            }
        }

        return fields;
    }

    internal static void ValidateSetLocalisation(byte[] input, CancellationToken cancellationToken)
    {
        using var csv = Open(input);
        var headers = LocalisationColumns(csv, "setid");
        var english = Array.IndexOf(headers, "english", 1);
        if (english < 0)
        {
            throw new InvalidDataException("The Steamworks set localisation CSV needs an english column.");
        }

        var ids = new HashSet<ulong>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = csv.GetString(0);
            if (!TryReadSetId(id, out var numericId) || !ids.Add(numericId) ||
                string.IsNullOrWhiteSpace(csv.GetString(english)))
            {
                throw new InvalidDataException($"Set localisation needs a unique positive set ID and an English name for each row. Check set '{id}'.");
            }
        }
    }

    private static string[] LocalisationColumns(CsvReader csv, params string[] keys)
    {
        var headers = csv.Headers.Select(ColumnName).ToArray();
        if (!headers.Take(keys.Length).SequenceEqual(keys) ||
            headers.Any(string.IsNullOrWhiteSpace) || headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Length)
        {
            throw new InvalidDataException("Expected key columns and unique language columns from a Steamworks localisation export.");
        }

        return headers;
    }

    internal static CsvReader Open(byte[] input) => CsvReader.Create(input, new CsvReaderOptions
    {
        HasHeader = true,
        Separator = ',',
        MalformedData = CsvMalformedDataHandling.Throw,
        FieldCountMismatch = CsvFieldCountHandling.Throw,
    });

    private static string ColumnName(string header) => header.Split('(', 2)[0].Trim();

    internal static bool TryReadSetId(string value, out ulong id) =>
        ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;

    private static bool TryProgressValue(string value, out double number) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);
}
