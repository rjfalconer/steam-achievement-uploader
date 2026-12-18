using System.Text;
using AchievementUploader.Models;
using AchievementUploader.Services;
using CsvHelper;
using ImageMagick;

namespace AchievementUploader.Test;

public class SteamworksBulkExportTests
{
    private const string DefinitionsHeader = """
        "api_name (required, unique; the name your game passes to the API)",setid (optional; the id of a set that already exists),"permission (one of Client, GameServer, OfficialGameServer)",spoiler (true or false),archived (true or false),"progress_stat_name (optional; the name of a stat that already exists, blank for no progress bar)","progress_stat_min (number, no lower than the stat's own min)","progress_stat_max (number, above min and no higher than the stat's own max)"
        """;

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
            SteamworksBulkExport.Write(480, achievements, output);

            using var definitions = CsvReader.FromFile(Path.Combine(output, "480-achievements-definitions.csv"));
            Assert.That(File.ReadLines(Path.Combine(output, "480-achievements-definitions.csv")).First(), Is.EqualTo(DefinitionsHeader));
            Assert.That(definitions.Read(), Is.True);
            Assert.That(definitions.GetString(0), Is.EqualTo("ACH_WIN"));
            Assert.That(definitions.GetString(1), Is.EqualTo("42"));
            Assert.That(definitions.GetString(2), Is.EqualTo("GameServer"));
            Assert.That(definitions.GetString(3), Is.EqualTo("true"));
            Assert.That(definitions.GetString(6), Is.EqualTo("0"));

            using var localisation = CsvReader.FromFile(Path.Combine(output, "480-achievements-localisation.csv"));
            Assert.That(localisation.Read(), Is.True);
            Assert.That(localisation.GetString("english"), Is.EqualTo("A win, at last"));
            Assert.That(localisation.Read(), Is.True);
            Assert.That(localisation.GetString("english"), Is.EqualTo("Well done"));
            Assert.That(File.Exists(Path.Combine(output, "ACH_WIN_ACHIEVED.png")), Is.True);
            Assert.That(File.Exists(Path.Combine(output, "ACH_WIN_UNACHIEVED.png")), Is.False);
            using var normalised = new MagickImage(Path.Combine(output, "ACH_WIN_ACHIEVED.png"));
            Assert.That((normalised.Width, normalised.Height), Is.EqualTo((256u, 256u)));
            Assert.Throws<IOException>(() => SteamworksBulkExport.Write(480, achievements, output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public void PreparesNativeExportsWithoutChangingAnyCsvBytes()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var root = directory.FullName;
            var definitions = Path.Combine(root, "definitions.csv");
            var localisation = Path.Combine(root, "localisation.csv");
            var sets = Path.Combine(root, "sets.csv");
            var output = Path.Combine(root, "output");
            File.WriteAllText(definitions, DefinitionsHeader + "\r\nACH_WIN,42,OfficialGameServer,true,true,timer,0.5,3.25\r\n" +
                "ACH_TEST,,Client,false,false,,0,0\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            File.WriteAllText(localisation, """
                api_name (required; must match an api_name from the definitions CSV),field (name or description),english,french
                ACH_WIN,name,"A win, at last",Une victoire
                ACH_WIN,description,Well done,Très bien
                """);
            File.WriteAllText(sets, "setid (required; the id of a set that already exists),french,english\n42,Exemples,Examples\n");

            using (var image = new MagickImage(MagickColors.Red, 96, 128))
            {
                image.Write(Path.Combine(root, "ACH_WIN_achieved.png"));
            }

            using (var image = new MagickImage(MagickColors.Blue, 96, 128))
            {
                image.Write(Path.Combine(root, "ACH_WIN_unachieved.png"));
            }

            var count = SteamworksBulkExport.WriteNative(480, definitions, output, localisation, sets, root);

            Assert.That(count, Is.EqualTo(2));
            Assert.That(File.ReadAllBytes(Path.Combine(output, "480-achievements-definitions.csv")), Is.EqualTo(File.ReadAllBytes(definitions)));
            Assert.That(File.ReadAllBytes(Path.Combine(output, "480-achievements-localisation.csv")), Is.EqualTo(File.ReadAllBytes(localisation)));
            Assert.That(File.ReadAllBytes(Path.Combine(output, "480-achievement-sets-localisation.csv")), Is.EqualTo(File.ReadAllBytes(sets)));
            using var achieved = new MagickImage(Path.Combine(output, "ACH_WIN_ACHIEVED.png"));
            using var unachieved = new MagickImage(Path.Combine(output, "ACH_WIN_UNACHIEVED.png"));
            Assert.That((achieved.Width, achieved.Height), Is.EqualTo((256u, 256u)));
            Assert.That((unachieved.Width, unachieved.Height), Is.EqualTo((256u, 256u)));
            using var pixels = unachieved.GetPixels();
            var colour = pixels.GetPixel(128, 128).ToColor();
            Assert.That(colour, Is.Not.Null);
            Assert.That(colour!.B, Is.GreaterThan(colour.R));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestCase("ACH_WIN,abc,GameServer,false,false,,0,0", "setid")]
    [TestCase("ACH_WIN,,2,false,false,,0,0", "permission")]
    [TestCase("ACH_WIN,,Client,1,false,,0,0", "spoiler")]
    [TestCase("ACH_WIN,,Client,false,false,timer,2,1", "progress range")]
    [TestCase("ACH_WIN,,Client,false,false,,0,0\r\nACH_WIN,,Client,false,false,,0,0", "unique API name")]
    public void RejectsInvalidNativeDefinitionsBeforeCreatingOutput(string rows, string error)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var definitions = Path.Combine(directory.FullName, "definitions.csv");
            var output = Path.Combine(directory.FullName, "output");
            File.WriteAllText(definitions, DefinitionsHeader + "\r\n" + rows + "\r\n");

            var exception = Assert.Throws<InvalidDataException>(() => SteamworksBulkExport.WriteNative(480, definitions, output));

            Assert.That(exception.Message, Does.Contain(error));
            Assert.That(Directory.Exists(output), Is.False);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public void RejectsCaseOnlyNameCollisionsEvenWithoutIcons()
    {
        var achievements = new Achievement[]
        {
            new() { Id = "ACH_WIN" },
            new() { Id = "ach_win" },
        };

        var exception = Assert.Throws<InvalidDataException>(() => SteamworksBulkExport.Write(480, achievements, "output"));

        Assert.That(exception.Message, Does.Contain("unique API name"));
    }

    [TestCase("123456-achievements-definitions.csv", null, null)]
    [TestCase("definitions.csv", "123456-achievements-localisation.csv", null)]
    [TestCase("definitions.csv", null, "123456-achievement-sets-localisation.csv")]
    public void RefusesToRelabelExportsForAnotherApp(string definitions, string? localisation, string? sets)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var output = Path.Combine(directory.FullName, "output");
            var error = Assert.Throws<InvalidDataException>(() =>
                SteamworksBulkExport.WriteNative(123, definitions, output, localisation, sets));
            Assert.That(error!.Message, Does.Contain("different AppID"));
            Assert.That(Directory.Exists(output), Is.False);
        }
        finally { directory.Delete(); }
    }

    [Test]
    public void RejectsInvalidMigratedSetIds()
    {
        var achievements = new Achievement[] { new() { Id = "ACH_WIN", SteamSetId = "not-a-set" } };

        var exception = Assert.Throws<InvalidDataException>(() => SteamworksBulkExport.Write(480, achievements, "output"));

        Assert.That(exception.Message, Does.Contain("setid"));
    }

    [Test]
    public void RejectsIconMatchingBothNativeAndOriginalNames()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory.FullName, "ACH_WIN_ACHIEVED.png"), []);
            var achievements = new Achievement[]
            {
                new() { Id = "ACH_WIN" },
                new() { Id = "ACH_WIN_ACHIEVED" },
            };

            var exception = Assert.Throws<InvalidDataException>(() => SteamworksBulkExport.AssignIcons(achievements, directory.FullName));

            Assert.That(exception.Message, Does.Contain("matches more than one achievement"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestCase(".PNG", ".JPG")]
    [TestCase(".JPG", ".JpEg")]
    [TestCase(".JPEG", ".PNG")]
    public void FindsSteamworksIconStemsWithCaseInsensitiveExtensions(string achievedExtension, string unachievedExtension)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var achievedName = "ACH_WIN_ACHIEVED" + achievedExtension;
            var unachievedName = "ACH_WIN_UNACHIEVED" + unachievedExtension;
            foreach (var name in new[] { achievedName, unachievedName, "ACH_WIN.png" })
            {
                File.WriteAllBytes(Path.Combine(directory.FullName, name), []);
            }

            var achievement = new Achievement { Id = "ACH_WIN" };
            SteamworksBulkExport.AssignIcons([achievement], directory.FullName);

            Assert.That(Path.GetFileName(achievement.IconPath), Is.EqualTo(achievedName).IgnoreCase);
            Assert.That(Path.GetFileName(achievement.UnachievedIconPath), Is.EqualTo(unachievedName).IgnoreCase);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
