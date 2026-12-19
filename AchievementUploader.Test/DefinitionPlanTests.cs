using AchievementUploader.Models;
using AchievementUploader.Services;
using static AchievementUploader.Models.SteamAchievementPermission;

namespace AchievementUploader.Test;

public class DefinitionPlanTests
{
    private static readonly StatDefinition Counter = new("Games", GameServer, true, 0, null, 0, "Games");
    private static readonly AchievementDefinition Achievement =
        new("PLAY", GameServer, false, false, "", "Games", 0, 10, "Play", "Play ten games");
    private static readonly DefinitionPackage Desired = new(123, [Counter], [Achievement]);
    private static readonly SteamworksDraft Empty = new(123, 100, [], [], []);

    [Test]
    public void NewDefinitionsReferToStatsInTheSamePlan()
    {
        var plan = new DefinitionPlan(Desired, Empty);
        Assert.That(plan.Conflicts, Is.Empty);
        Assert.That(plan.NewStats, Is.EqualTo(new[] { Counter }));
        Assert.That(plan.NewAchievements, Is.EqualTo(new[] { Achievement }));
        Assert.That(plan.Fingerprint, Is.EqualTo(new DefinitionPlan(Desired, Empty).Fingerprint));
    }

    [Test]
    public void MatchingRowsAreSkippedAndOmittedRowsArePreserved()
    {
        var draft = Empty with
        {
            Stats = [Counter, Counter with { ApiName = "Other" }],
            Achievements = [Achievement with { ApiName = "RETIRED", Archived = true }, Achievement]
        };
        var plan = new DefinitionPlan(Desired, draft);
        Assert.That(plan.Conflicts, Is.Empty);
        Assert.That(plan.Unchanged, Is.EqualTo(2));
        Assert.That(plan.Preserved, Is.EqualTo(2));
        Assert.That(plan.NewAchievements, Is.Empty);
        Assert.That(plan.NewStats, Is.Empty);
    }

    [Test]
    public void DifferentNamesThatVaryOnlyByCaseAreNeverAdded()
    {
        var plan = new DefinitionPlan(Desired, Empty with { Stats = [Counter with { ApiName = "games" }] });
        Assert.That(plan.NewStats, Is.Empty);
        Assert.That(plan.Conflicts, Has.Count.EqualTo(1));
        Assert.Throws<InvalidDataException>(() =>
            new DefinitionPlan(Desired with { Stats = [Counter, Counter with { ApiName = "games" }] }, Empty));
    }

    [Test]
    public void ExistingRowsAreNeverOverwrittenOrMoved()
    {
        var draft = Empty with
        {
            Stats = [Counter with { Permission = Client }],
            Achievements = [Achievement with { SetId = "12", Description = "Custom text" }]
        };
        var plan = new DefinitionPlan(Desired, draft);
        Assert.That(plan.Conflicts, Has.Count.EqualTo(2));
        Assert.That(plan.NewStats, Is.Empty);
        Assert.That(plan.NewAchievements, Is.Empty);
    }

    [Test]
    public void UpdateDoesNotAllowStatChangesCaseOnlyRenamesOrInvalidLinks()
    {
        var draft = Empty with { Stats = [Counter], Achievements = [Achievement] };
        var stat = Desired with { Stats = [Counter with { Default = 2 }] };
        var renamed = Desired with { Achievements = [Achievement with { ApiName = "play" }] };
        var broken = Desired with { Achievements = [Achievement with { ProgressStat = "Other" }] };
        foreach (var source in new[] { stat, renamed, broken })
        {
            Assert.That(new DefinitionPlan(source, draft, update: true).Conflicts, Is.Not.Empty);
        }
    }

    [Test]
    public void CountsArchivedAndOmittedAchievementsTowardsTheLimit()
    {
        var draft = Empty with
        {
            MaxAchievements = 1,
            Achievements = [Achievement with { ApiName = "OLD", Archived = true }]
        };
        Assert.That(new DefinitionPlan(Desired, draft).Conflicts.Single(), Does.Contain("limit of 1"));
    }

    [Test]
    public void ProtectsAppAndSetIdentity()
    {
        Assert.Throws<InvalidDataException>(() => new DefinitionPlan(Desired, Empty with { AppId = 234 }));
        var move = Desired with { Achievements = [Achievement with { SetId = "1234567890123456789" }] };
        Assert.That(new DefinitionPlan(move, Empty).Conflicts.Single(), Does.Contain("unknown set"));
        Assert.That(new DefinitionPlan(move, Empty with { SetIds = ["1234567890123456789"] }).Conflicts, Is.Empty);
    }

    [Test]
    public void ChecksLinkedStatNamePermissionTypeAndBounds()
    {
        foreach (var stat in new[] { Counter with { Permission = Client }, Counter with { Min = 1 },
            Counter with { Max = 9 }, Counter with { Type = "FLOAT" }, Counter with { ApiName = "games" } })
        {
            var plan = new DefinitionPlan(Desired with { Stats = [] }, Empty with { Stats = [stat] });
            Assert.That(plan.Conflicts.Single(), Does.Contain("linked"), stat.ToString());
        }

        var fraction = Desired with { Achievements = [Achievement with { ProgressMax = 3.5 }] };
        Assert.That(new DefinitionPlan(fraction, Empty).Conflicts.Single(), Does.Contain("linked"));
        Assert.That(new DefinitionPlan(Desired with { Stats = [] }, Empty).Conflicts.Single(), Does.Contain("linked"));
    }

    [Test]
    public void RejectsStatsAndAchievementsSharingAName()
    {
        var package = Desired with { Achievements = [Achievement with { ApiName = "Games" }] };
        Assert.That(new DefinitionPlan(package, Empty).Conflicts.Single(), Does.Contain("both"));
    }

    [Test]
    public void ReadsPreparedFilesAndKeepsClientAndServerPermissionsSeparate()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var folder = Path.Combine(root.FullName, "package");
            SteamworksBulkExport.Write(123, [new Achievement
            {
                Id = "PLAY",
                DisplayName = "Play",
                Description = "Play ten games",
                Permission = GameServer,
                LinkedStat = "Games",
                MaxStatValue = 10
            }], folder);
            File.WriteAllText(Path.Combine(folder, "123-stats.csv"),
                "api_name,permission,increment_only,min,max,default,display_name\n" +
                "Games,GameServer,true,0,,0,Games\nMarker,Client,true,0,1,0,Ready\nStreak,GameServer,false,0,,0,Streak\n");
            var read = DefinitionPackage.Read(123, folder);
            Assert.That(read.Achievements.Single(), Is.EqualTo(Achievement));
            Assert.That(read.Stats[0], Is.EqualTo(Counter));
            Assert.That(read.Stats[1], Is.EqualTo(new StatDefinition("Marker", Client, true, 0, 1, 0, "Ready")));
            Assert.That(read.Stats[2].IncrementOnly, Is.False);
            Assert.Throws<InvalidDataException>(() => DefinitionPackage.Read(234, folder));
            File.WriteAllText(Path.Combine(folder, "234-stats.csv"), "");
            Assert.Throws<InvalidDataException>(() => DefinitionPackage.Read(123, folder));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [TestCase("Counter,GameServer,true,0,1,2,Value")]
    [TestCase("Counter,Server,true,0,1,0,Value")]
    [TestCase("Counter,Client,no,0,,0,Value")]
    [TestCase("Counter,Client,true,0,1.5,0,Value")]
    public void RejectsInvalidIntegersFlagsAndPermissions(string row)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "123-stats.csv"),
                "api_name,permission,increment_only,min,max,default,display_name\n" + row);
            Assert.Throws<InvalidDataException>(() => DefinitionPackage.Read(123, root.FullName));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
