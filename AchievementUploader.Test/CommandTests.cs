using System.CommandLine;
using AchievementUploader.Models;

namespace AchievementUploader.Test;

public class CommandTests
{
    [Test]
    public void BareCsvAndCredentialOptionsCannotSelectAWriter()
    {
        Assert.That(Program.Create().Parse("--csv achievements.csv --app-id 123 --use-login").Errors, Is.Not.Empty);
        Assert.That(Program.Create().Parse("sync --csv achievements.csv --app-id 123 --session-id test").Errors, Is.Not.Empty);
        Assert.That(Program.Create().Parse("rename --app-id 123 --map names.json --backup export.json --update").Errors, Is.Not.Empty);
    }

    [Test]
    public async Task OfflineCompactCsvRequiresTheSelectedAppAndExplicitUpdates()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var csv = Path.Combine(temp.FullName, "achievements.csv");
            await File.WriteAllTextAsync(csv, "ID,Display Name,Description,Hidden\nFIRST,Victory,Win a race,true\n");
            var current = new FileInfo(Path.Combine(temp.FullName, "draft.json"));
            var row = new AchievementDefinition("FIRST", SteamAchievementPermission.GameServer, true, false, "",
                "", 0, 0, "First", "Win a race");
            await DraftFiles.WriteAsync(current, new SteamworksDraft(123, 100, [], [], [row]), default);

            int Preview(string app, params string[] options)
            {
                string[] args = ["sync", "--app-id", app, "--csv", csv, "--current", current.FullName, .. options];
                return Program.Create().Parse(args).Invoke();
            }

            Assert.That(Preview("123"), Is.EqualTo(1));
            Assert.That(Preview("123", "--update"), Is.Zero);
            Assert.That(Preview("234", "--update"), Is.EqualTo(1));
            Assert.That(Preview("123", "--update", "--apply", "hash"), Is.EqualTo(1));
            Assert.That(Preview("123", "--use-login"), Is.EqualTo(1));
            Assert.That(Preview("123", "--input", temp.FullName), Is.EqualTo(1));
            Assert.That(Preview("123", "--update", "--permission", "GameServer"), Is.Zero);
            Assert.That(Preview("123", "--update", "--permission", "99"), Is.Not.Zero);
        }
        finally { temp.Delete(recursive: true); }
    }
}
