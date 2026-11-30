using AchievementUploader.Models;
using AchievementUploader.Services;
using CsvHelper;
using ImageMagick;

namespace AchievementUploader.Test;

public class SteamworksBulkExportTests
{
    [Test]
    public async Task PreparesSetAssignmentsLocalisationAndIcons()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var input = Path.Combine(directory.FullName, "authoring.csv");
            await File.WriteAllTextAsync(input, "ID,Display Name,Description,Hidden,setid\nACH_WIN,\"A win, at last\",Well done,1,42\n");
            var achievements = await CsvParser.ParseAchievementsAsync(input);
            var icon = Path.Combine(directory.FullName, "earned.jpg");
            using (var image = new MagickImage(MagickColors.Red, 128, 96))
            {
                image.Write(icon);
            }

            achievements[0].IconPath = icon;
            achievements[0].Permission = SteamAchievementPermission.GameServer;
            var output = Path.Combine(directory.FullName, "output");
            SteamworksBulkExport.Write(480, achievements, output, generateUnachieved: true);

            using var definitions = CsvReader.FromFile(Path.Combine(output, "480-achievements-definitions.csv"));
            Assert.That(definitions.Read(), Is.True);
            Assert.That(definitions.GetString("api_name"), Is.EqualTo("ACH_WIN"));
            Assert.That(definitions.GetString("setid"), Is.EqualTo("42"));
            Assert.That(definitions.GetString("permission"), Is.EqualTo("GameServer"));
            Assert.That(definitions.GetString("spoiler"), Is.EqualTo("true"));
            Assert.That(definitions.GetString("progress_stat_min"), Is.Empty);

            using var localisation = CsvReader.FromFile(Path.Combine(output, "480-achievements-localisation.csv"));
            Assert.That(localisation.Read(), Is.True);
            Assert.That(localisation.GetString("english"), Is.EqualTo("A win, at last"));
            Assert.That(localisation.Read(), Is.True);
            Assert.That(localisation.GetString("english"), Is.EqualTo("Well done"));
            Assert.That(File.Exists(Path.Combine(output, "ACH_WIN_ACHIEVED.png")), Is.True);
            Assert.That(File.Exists(Path.Combine(output, "ACH_WIN_UNACHIEVED.png")), Is.True);
            using var normalised = new MagickImage(Path.Combine(output, "ACH_WIN_ACHIEVED.png"));
            Assert.That((normalised.Width, normalised.Height), Is.EqualTo((256u, 256u)));
            Assert.Throws<IOException>(() => SteamworksBulkExport.Write(480, achievements, output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
