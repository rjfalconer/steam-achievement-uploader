using System.Globalization;
using AchievementUploader.Models;
using CsvHelper;

namespace AchievementUploader.Services;

public static class CsvParser
{
    public static async Task<List<Achievement>> ParseAchievementsAsync(string csvFilePath, CancellationToken cancellationToken = default)
    {
        using var csv = CsvReader.Create(await File.ReadAllBytesAsync(csvFilePath, cancellationToken), new CsvReaderOptions
        {
            HasHeader = true,
            Separator = ',',
            MalformedData = CsvMalformedDataHandling.Throw,
        });

        var headers = csv.Headers.Select(h => h.Trim().ToLowerInvariant()).ToArray();
        var optional = headers.Skip(4).Where(h => h != "setid").ToArray();
        if (!headers.Take(4).SequenceEqual(["id", "display name", "description", "hidden"]) ||
            headers.Count(h => h == "setid") > 1 ||
            !(optional.Length == 0 || optional.SequenceEqual(["stat", "min", "max"])))
        {
            throw new InvalidDataException("Expected ID,Display Name,Description,Hidden with optional setid and Stat,Min,Max. Use --input or prepare --definitions for Steamworks exports.");
        }

        var set = Array.IndexOf(headers, "setid");
        int Column(int i) => set >= 0 && set <= i ? i + 1 : i;
        var names = new HashSet<string>(DefinitionRules.NameComparer);
        var rows = new List<Achievement>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = csv.GetString(0);
            DefinitionRules.AddName(names, id);
            // Also accept the documented positional progress triple after a four-column header.
            var extra = csv.FieldCount - headers.Length;
            if ((extra != 0 && !(optional.Length == 0 && extra == 3)) || string.IsNullOrWhiteSpace(csv.GetString(1)))
            {
                throw new InvalidDataException($"Check the display name and column count for '{id}'.");
            }

            var hidden = csv.GetString(3).Trim().ToLowerInvariant() switch
            {
                "true" or "1" => true,
                "false" or "0" => false,
                _ => throw new InvalidDataException($"Hidden must be true, false, 1, or 0 for '{id}'.")
            };
            var setId = set < 0 ? "" : csv.GetString(set);
            if (setId != "" && !SteamworksCsv.TryReadSetId(setId, out _))
            {
                throw new InvalidDataException($"Expected a positive setid for '{id}'.");
            }

            var hasRange = extra == 3 || optional.Length == 3;
            var stat = hasRange ? csv.GetString(Column(4)) : "";
            var minText = hasRange ? csv.GetString(Column(5)) : "";
            var maxText = hasRange ? csv.GetString(Column(6)) : "";
            int min = 0, max = 0;
            if (stat == "" ? minText != "" || maxText != "" :
                stat.Trim() != stat || stat.Any(char.IsControl) ||
                !int.TryParse(minText, NumberStyles.Integer, CultureInfo.InvariantCulture, out min) ||
                !int.TryParse(maxText, NumberStyles.Integer, CultureInfo.InvariantCulture, out max) || min >= max)
            {
                throw new InvalidDataException($"Expected a stat name and increasing integer range for '{id}'.");
            }

            rows.Add(new Achievement
            {
                Id = id,
                DisplayName = csv.GetString(1),
                Description = csv.GetString(2),
                Hidden = hidden,
                SteamSetId = setId == "" ? null : setId,
                LinkedStat = stat,
                MinStatValue = min,
                MaxStatValue = max
            });
        }

        if (rows.Count == 0) throw new InvalidDataException("The achievement CSV is empty.");
        return rows;
    }
}
