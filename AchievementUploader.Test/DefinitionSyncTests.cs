using System.Net;
using System.Text;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader.Test;

public class DefinitionSyncTests
{
    private const string App = """{"success":1,"app":{"appid":"123"}}""";
    private const string Empty = """
        {"success":1,"limits":{"max_achievements":100},"schema":{"stats":[],"groups":[]}}
        """;
    private const string StatsOnly = """
        {"success":1,"limits":{"max_achievements":100},"schema":{"stats":{
          "19":{"type":"INT","name":"Runs","permission":"1","min":"0","incrementonly":true,"display":{"name":"Runs"}}
        }}}
        """;
    private const string Populated = """
        {
          "success":1,"limits":{"max_achievements":100},
          "schema":{"stats":{
            "19":{"type":"INT","name":"Runs","permission":"1","min":"0","default":0,
                  "incrementonly":"1","aggregated":false,"display":{"name":"Runs"}},
            "20":{"type":"ACHIEVEMENTS","bits":{
              "0":{"name":"TEN","permission":1,"display":{"name":{"english":"Ten"},"desc":{"english":"Ten runs"}},
                   "progress":{"value":{"operation":"statvalue","operand1":"Runs"},"min_val":"0","max_val":10}}
            }}
          },"groups":[]}
        }
        """;

    private static readonly DefinitionPackage Package = new(123,
        [new("Runs", SteamAchievementPermission.GameServer, true, 0, null, 0, "Runs")],
        [new("TEN", SteamAchievementPermission.GameServer, false, false, "", "Runs", 0, 10, "Ten", "Ten runs")]);

    private static SteamApiClient Client(Func<HttpRequestMessage, Task<string>> respond)
    {
        var session = new SteamSession { AppId = "123", SessionId = "fixture", SteamLoginSecure = "fixture" };
        return new SteamApiClient(session, new StubHttpMessageHandler(async (request, _) =>
        {
            Assert.That(request.RequestUri!.GetLeftPart(UriPartial.Authority), Is.EqualTo("https://partner.steamgames.com"));
            Assert.That(request.RequestUri.PathAndQuery, Does.EndWith("/123"));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(await respond(request), Encoding.UTF8, "application/json")
            };
        }));
    }

    [Test]
    public async Task DryRunReadsDraftWithoutPostingAndRefusesAStalePlan()
    {
        using var client = Client(request =>
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            return Task.FromResult(request.RequestUri!.AbsolutePath switch
            {
                "/achievements/ajaxgetappinfo/123" => App,
                "/achievements/ajaxgetstatsschema/123" => Empty,
                _ => throw new AssertionException("Unexpected request")
            });
        });
        var draft = await client.ReadDraftAsync(default);
        Assert.That(await SyncCommand.RunAsync(Package, draft, client, null, default), Is.Zero);
        var reviewed = new DefinitionPlan(Package, draft).Fingerprint;
        var changed = draft with { MaxAchievements = 99 };
        await Assert.ThrowsAsync<InvalidOperationException>(() => SyncCommand.RunAsync(Package, changed, client, reviewed, default));
        var edited = Package with { Stats = [Package.Stats[0] with { DisplayName = "Edit" }] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => SyncCommand.RunAsync(edited, draft, client, reviewed, default));
    }

    [Test]
    public async Task RejectsUnexpectedAppBeforeReadingOrWritingDefinitions()
    {
        using var client = Client(request =>
        {
            Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/achievements/ajaxgetappinfo/123"));
            return Task.FromResult("""{"success":1,"app":{"appid":234}}""");
        });
        await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadDraftAsync(default));
    }

    [TestCase("""{"success":0,"schema":{"stats":[]}}""")]
    [TestCase("""{"success":1,"appid":234,"limits":{"max_achievements":100},"schema":{"stats":[]}}""")]
    [TestCase("""{"success":1,"limits":{"max_achievements":100},"schema":{"appid":"234","stats":[]}}""")]
    [TestCase("""{"success":1,"limits":{},"schema":{"stats":[]}}""")]
    public async Task FailedAndAmbiguousResponsesAreNeverAnEmptyDraft(string response)
    {
        using var client = Client(request =>
            Task.FromResult(request.RequestUri!.AbsolutePath.Contains("ajaxgetappinfo") ? App : response));
        await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadDraftAsync(default));
    }

    [Test]
    public async Task CreatesStatsFirstUsesTheAllocatedIdAndVerifiesTheFinalDraft()
    {
        var paths = new List<string>();
        using var client = Client(async request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            paths.Add(path);
            if (request.Method == HttpMethod.Get)
            {
                return path switch
                {
                    "/achievements/ajaxgetappinfo/123" => App,
                    "/achievements/ajaxgetstatsschema/123" => paths.Count switch { 2 => Empty, 7 => StatsOnly, _ => Populated },
                    "/apps/stats/123" => """<span id="max_statid_used">18</span>""",
                    _ => throw new AssertionException("Unexpected GET")
                };
            }

            Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
            var body = await request.Content!.ReadAsStringAsync();
            switch (path)
            {
                case "/apps/newstat/123":
                    Assert.That(body, Does.Contain("maxstatid=18"));
                    return """{"maxstatid":"19","stat":{"stat_id":19,"name":"stat_19"}}""";
                case "/apps/savestat/123":
                    foreach (var field in new[] { "statid=19", "apiname=Runs", "stattype=INT", "permission=1",
                        "incrementonly=true", "aggregated=false", "min=0", "default=0", "max=", "maxchange=", "windowsize=" })
                    {
                        Assert.That(body.Split('&'), Does.Contain(field));
                    }

                    return """{"saved":true,"stat":{"stat_id":"19","name":"Runs"}}""";
                case "/achievements/ajaxcreateorupdateachievement/123":
                    var fields = new Dictionary<string, string>();
                    foreach (var part in (MultipartFormDataContent)request.Content)
                    {
                        fields.Add(part.Headers.ContentDisposition!.Name!.Trim('"'), await part.ReadAsStringAsync());
                    }

                    Assert.That(fields.ContainsKey("statid") || fields.ContainsKey("bitid"), Is.False);
                    Assert.That(fields["name"], Is.EqualTo("TEN"));
                    Assert.That(fields["progressstat"], Is.EqualTo("Runs"));
                    Assert.That(fields["progressmax"], Is.EqualTo("10"));
                    Assert.That(fields["setby"], Is.EqualTo("1"));
                    Assert.That(fields["displaydesc"], Does.Contain("Ten runs"));
                    return """{"success":1,"statid":20,"bitid":"0"}""";
                default:
                    throw new AssertionException("Unexpected POST");
            }
        });
        var draft = await client.ReadDraftAsync(default);
        var reviewed = new DefinitionPlan(Package, draft).Fingerprint;
        Assert.That(await SyncCommand.RunAsync(Package, draft, client, reviewed, default), Is.Zero);
        Assert.That(paths, Is.EqualTo(new[]
        {
            "/achievements/ajaxgetappinfo/123", "/achievements/ajaxgetstatsschema/123", "/apps/stats/123",
            "/apps/newstat/123", "/apps/savestat/123",
            "/achievements/ajaxgetappinfo/123", "/achievements/ajaxgetstatsschema/123",
            "/achievements/ajaxcreateorupdateachievement/123",
            "/achievements/ajaxgetappinfo/123", "/achievements/ajaxgetstatsschema/123"
        }));
        var repeat = new DefinitionPlan(Package, await client.ReadDraftAsync(default));
        Assert.That(repeat.Unchanged, Is.EqualTo(2));
        Assert.That(repeat.Conflicts, Is.Empty);
    }

    [TestCase("""{"maxstatid":18,"stat":{"stat_id":18}}""", 0)]
    [TestCase("""{"maxstatid":19,"stat":{"stat_id":19,"name":"Existing"}}""", 0)]
    [TestCase("""{"maxstatid":19,"stat":{"stat_id":19}}""", 1)]
    public async Task RejectsReusedIdsAndStopsAfterAFailedSave(string created, int expectedSaves)
    {
        var saves = 0;
        using var client = Client(request =>
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/apps/stats/123": return Task.FromResult("""<span id="max_statid_used">18</span>""");
                case "/apps/newstat/123": return Task.FromResult(created);
                case "/apps/savestat/123":
                    saves++;
                    return Task.FromResult("""{"saved":false}""");
                default: throw new AssertionException("Unexpected request after failure");
            }
        });
        var draft = new SteamworksDraft(123, 100, [], [], []);
        var reviewed = new DefinitionPlan(Package, draft).Fingerprint;
        await Assert.ThrowsAsync<InvalidDataException>(() => SyncCommand.RunAsync(Package, draft, client, reviewed, default));
        Assert.That(saves, Is.EqualTo(expectedSaves));
    }

    [Test]
    public async Task StopsBeforeLinkedAchievementsIfTheSavedStatIsMissing()
    {
        using var client = Client(request => Task.FromResult(request.RequestUri!.AbsolutePath switch
        {
            "/apps/stats/123" => """<span id="max_statid_used">0</span>""",
            "/apps/newstat/123" => """{"stat":{"stat_id":1},"maxstatid":1}""",
            "/apps/savestat/123" => """{"saved":true,"stat":{"stat_id":1,"name":"Runs"}}""",
            "/achievements/ajaxgetappinfo/123" => App,
            "/achievements/ajaxgetstatsschema/123" => Empty,
            _ => throw new AssertionException("Unexpected achievement write")
        }));

        var plan = new DefinitionPlan(Package, new SteamworksDraft(123, 100, [], [], []));
        await Assert.ThrowsAsync<InvalidDataException>(() => client.AddDefinitionsAsync(plan, default));
    }

    [Test]
    public async Task ReadsClientMarkersAndSetAssignmentsWithoutAssumingNumericGameIds()
    {
        const string schema = """
            {"success":1,"limits":{"max_achievements":"100"},"schema":{
              "groups":{"1234567890123456789":{"name":"More"}},
              "stats":{
                "10":{"type":"INT","name":"Ready","min":0,"max":"1","incrementonly":"1","display":{"name":"Ready"}},
                "33":{"type":"ACHIEVEMENTS","bits":[{"name":"BEGIN","groupid":"1234567890123456789",
                     "permission":"2","progress":false,"display":{"hidden":"1","name":"Begin","desc":{"english":"Start"}}}]}
              }}}
            """;
        using var client = Client(request => Task.FromResult(request.RequestUri!.AbsolutePath.Contains("ajaxgetappinfo") ? App : schema));
        var draft = await client.ReadDraftAsync(default);
        Assert.That(draft.Stats.Single(), Is.EqualTo(new StatDefinition("Ready", SteamAchievementPermission.Client,
            true, 0, 1, 0, "Ready")));
        Assert.That(draft.Achievements.Single(), Is.EqualTo(new AchievementDefinition("BEGIN",
            SteamAchievementPermission.OfficialGameServer, true, false, "1234567890123456789", "", 0, 0, "Begin", "Start")));
        Assert.That(draft.SetIds.Single(), Is.EqualTo("1234567890123456789"));
    }

    [Test]
    public async Task RefusesToApplyAPlanToADifferentClient()
    {
        using var client = Client(_ => throw new AssertionException("Unexpected request for another app"));
        var plan = new DefinitionPlan(Package with { AppId = 234 }, new SteamworksDraft(234, 100, [], [], []));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.AddDefinitionsAsync(plan, default));
    }
}
