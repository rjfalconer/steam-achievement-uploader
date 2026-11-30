using AchievementUploader.Services;
using Shouldly;

namespace AchievementUploader.Test;

public class CsvParserTests
{
    [Test]
    public async Task ReadsExistingColumnOrderAndDefaults()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """"
                ID,Display Name,Description,Hidden
                1000,"Starts, strong","Said ""go""", TrUE ,steps,+2,10
                2000,Short,Missing optional fields,1
                3000,Blank,Empty optional fields,yes,,,
                4000
                """");

            var achievements = await CsvParser.ParseAchievementsAsync(path);

            achievements
                .Select(a => (a.Id, a.DisplayName, a.Description, a.Hidden, a.LinkedStat, a.MinStatValue, a.MaxStatValue))
                .ShouldBe(new[]
                {
                    ("1000", "Starts, strong", "Said \"go\"", true, (string?)"steps", 2, 10),
                    ("2000", "Short", "Missing optional fields", true, "", 0, 0),
                    ("3000", "Blank", "Empty optional fields", false, "", 0, 0),
                    ("4000", "", "", false, "", 0, 0)
                });
        }
        finally
        {
            File.Delete(path);
        }
    }
}
