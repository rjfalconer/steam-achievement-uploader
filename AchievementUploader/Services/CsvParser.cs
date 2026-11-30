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

        var achievements = new List<Achievement>();
        while (csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hidden = csv.GetString(3).Trim();
            achievements.Add(new Achievement
            {
                Id = csv.GetString(0),
                DisplayName = csv.GetString(1),
                Description = csv.GetString(2),
                Hidden = hidden.Equals("true", StringComparison.OrdinalIgnoreCase) || hidden == "1",
                LinkedStat = csv.GetString(4),
                MinStatValue = ReadStatValue(csv, 5),
                MaxStatValue = ReadStatValue(csv, 6),
            });
        }

        return achievements;
    }

    private static int ReadStatValue(CsvReader csv, int column)
    {
        return csv.GetSpan(column).IsEmpty ? 0 : csv.Parse<int>(column);
    }
}
