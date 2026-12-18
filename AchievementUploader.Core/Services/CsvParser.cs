using System.Text;
using AchievementUploader.Models;
using CsvHelper;

namespace AchievementUploader.Services;

public class CsvParser
{
    public static async Task<List<Achievement>> ParseAchievementsAsync(string csvFilePath, CancellationToken cancellationToken = default)
    {
        var content = await File.ReadAllTextAsync(csvFilePath, Encoding.UTF8, cancellationToken);
        using var csv = CsvReader.FromText(content, new CsvReaderOptions
        {
            HasHeader = true,
            Separator = ',',
        });

        var hasSetId = csv.TryGetFieldIndex("setid", out var setColumn);
        if (hasSetId && setColumn < 4)
        {
            throw new InvalidDataException("Put setid after the first four achievement columns.");
        }

        // setid is an optional named column and does not take the place of a positional stat field.
        int StatColumn(int index) => hasSetId && setColumn <= index ? index + 1 : index;
        var achievements = new List<Achievement>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hidden = csv.GetString(3).Trim();
            var setId = hasSetId ? csv.GetString(setColumn).Trim() : string.Empty;
            achievements.Add(new Achievement
            {
                Id = csv.GetString(0),
                DisplayName = csv.GetString(1),
                Description = csv.GetString(2),
                Hidden = hidden.Equals("true", StringComparison.OrdinalIgnoreCase) || hidden == "1",
                SteamSetId = setId.Length == 0 ? null : setId,
                LinkedStat = csv.GetString(StatColumn(4)),
                MinStatValue = ReadStatValue(csv, StatColumn(5)),
                MaxStatValue = ReadStatValue(csv, StatColumn(6)),
            });
        }

        return achievements;
    }

    private static int ReadStatValue(CsvReader csv, int column)
    {
        return csv.GetSpan(column).IsEmpty ? 0 : csv.Parse<int>(column);
    }
}
