using AchievementUploader.Services;

namespace AchievementUploader.Test;

public class CsvParserTests
{
    private const string Header = "ID,Display Name,Description,Hidden";

    private static async Task<bool> ParseAsync(string text)
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, text);
            var rows = await CsvParser.ParseAchievementsAsync(path);
            return rows.Single().Hidden;
        }
        finally { File.Delete(path); }
    }

    [TestCase("true", true)]
    [TestCase(" TrUE ", true)]
    [TestCase("1", true)]
    [TestCase("false", false)]
    [TestCase("0", false)]
    public async Task ReadsDocumentedVisibilityFlags(string value, bool expected) =>
        Assert.That(await ParseAsync($"{Header}\n1000,Starts strong,Win a race,{value}"), Is.EqualTo(expected));

    [Test]
    public async Task RetainsPositionalProgressAndQuotedText()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """"
                ID,Display Name,Description,Hidden
                1000,"Starts, strong","Said ""go""", TrUE ,steps,+2,10
                2000,Short,Missing optional fields,1
                """");
            var rows = await CsvParser.ParseAchievementsAsync(path);
            Assert.That((rows[0].DisplayName, rows[0].Description, rows[0].LinkedStat, rows[0].MinStatValue, rows[0].MaxStatValue),
                Is.EqualTo(("Starts, strong", "Said \"go\"", "steps", 2, 10)));
            Assert.That(rows[1].LinkedStat, Is.Empty);
        }
        finally { File.Delete(path); }
    }

    [TestCase("api_name,field,english\nFIRST,name,First across the line\nFIRST,description,Win a race")]
    [TestCase("api_name,permission,increment_only,min,max,default,display_name\nWins,Client,true,0,,0,Wins")]
    [TestCase("api_name (required),setid (optional),permission,spoiler,archived,progress_stat_name,min,max\nWIN,,Client,true,false,,0,0")]
    [TestCase(Header + "\nFIRST,First,Win a race")]
    [TestCase(Header + "\nFIRST,First,Win a race,ture")]
    [TestCase(Header + "\nFIRST,,Win a race,false")]
    [TestCase(Header + "\nFIRST,First,Win a race,false\nfirst,Other,Other,true")]
    [TestCase(Header + "\nFIRST,First,Win a race,false,Wins,1")]
    [TestCase(Header + "\nFIRST,First,Win a race,false,Wins,1,1")]
    [TestCase(Header + ",setid\nFIRST,First,Win a race,false,no")]
    public async Task RejectsForeignLayoutsAndMalformedRowsBeforePlanning(string input) =>
        await Assert.ThrowsAsync<InvalidDataException>(() => ParseAsync(input));
}
