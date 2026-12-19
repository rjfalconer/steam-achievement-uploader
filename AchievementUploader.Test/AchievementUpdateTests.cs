using System.Net;
using System.Text;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader.Test;

public class AchievementUpdateTests
{
    private const string Draft = """
        {"success":1,"limits":{"max_achievements":2},"schema":{"groups":{"5":{"name":"Set"}},"stats":{
          "1":{"type":"INT","name":"Wins","permission":1,"min":0},
          "7":{"type":"ACHIEVEMENTS","bits":{
            "0":{"name":"OTHER","display":{"name":{"english":"Other"},"desc":{"english":"Unrelated"}}},
            "3":{"name":"FIRST","permission":1,"groupid":"5","archived":true,
              "display":{"hidden":true,"icon":"old.jpg","icon_gray":"locked.jpg",
                "name":{"english":"First","french":"Premier","token":"TITLE"},
                "desc":{"english":"Win","french":"Gagner","token":"DESCRIPTION"}},
              "progress":{"value":{"operation":"statvalue","operand1":"Wins"},"min_val":0,"max_val":1}}
          }}
        }}}
        """;

    private static SteamApiClient Client(Func<string> schema, Func<HttpRequestMessage, Task<string>> post)
    {
        var session = new SteamSession { AppId = "123", SessionId = "fixture", SteamLoginSecure = "fixture" };
        return new(session, new StubHttpMessageHandler(async (request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            var data = path switch
            {
                "/achievements/ajaxgetappinfo/123" when request.Method == HttpMethod.Get => """{"success":1,"app":{"appid":123}}""",
                "/achievements/ajaxgetstatsschema/123" when request.Method == HttpMethod.Get => schema(),
                "/achievements/ajaxcreateorupdateachievement/123" or "/images/uploadachievement" when request.Method == HttpMethod.Post
                    => await post(request),
                _ => throw new AssertionException("Unexpected request " + path)
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(data, Encoding.UTF8, "application/json") };
        }));
    }

    private static DefinitionPackage Compact(EditorState editor, string title = "Victory") =>
        DefinitionPackage.FromCsv(editor.Draft, [new Achievement { Id = "FIRST", DisplayName = title, Description = "Win", Hidden = true }]);

    private static Dictionary<string, HttpContent> Fields(HttpRequestMessage request) =>
        ((MultipartFormDataContent)request.Content!).ToDictionary(c => c.Headers.ContentDisposition!.Name!.Trim('"'));

    [Test]
    public async Task ChangesRequireBothOptInAndTheCurrentLiveHash()
    {
        var state = Draft;
        using var client = Client(() => state, _ => throw new AssertionException("Unexpected write"));
        var editor = await client.ReadEditorAsync(default);
        var source = Compact(editor);
        var disabled = new DefinitionPlan(source, editor);
        Assert.That(disabled.Conflicts, Has.Count.EqualTo(1));
        Assert.That(await SyncCommand.RunAsync(disabled, client, disabled.Fingerprint, default), Is.EqualTo(1));
        var enabled = new DefinitionPlan(source, editor, update: true);
        Assert.That(enabled.Conflicts, Is.Empty);
        Assert.That(enabled.Updates, Has.Count.EqualTo(1));
        Assert.That(enabled.Preserved, Is.EqualTo(2));
        Assert.That(enabled.Fingerprint, Is.Not.EqualTo(disabled.Fingerprint));
        Assert.That(await SyncCommand.RunAsync(enabled, client, null, default), Is.Zero);
        await Assert.ThrowsAsync<InvalidOperationException>(() => SyncCommand.RunAsync(enabled, client, disabled.Fingerprint, default));
        var offline = new DefinitionPlan(source, editor.Draft, update: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => SyncCommand.RunAsync(offline, client, offline.Fingerprint, default));

        state = Draft.Replace("Premier", "Edited");
        var changed = new DefinitionPlan(source, await client.ReadEditorAsync(default), update: true);
        Assert.That(changed.Fingerprint, Is.Not.EqualTo(enabled.Fingerprint));
        await Assert.ThrowsAsync<InvalidOperationException>(() => SyncCommand.RunAsync(changed, client, enabled.Fingerprint, default));
        await Assert.ThrowsAsync<InvalidDataException>(() => SyncCommand.RunAsync(enabled, client, enabled.Fingerprint, default));
    }

    [Test]
    public async Task CompactCsvUpdatesOnlySuppliedFieldsOnTheSameSlotAndRepeatsCleanly()
    {
        var state = Draft;
        var writes = 0;
        using var client = Client(() => state, async request =>
        {
            writes++;
            var data = Fields(request);
            Assert.That(await data["statid"].ReadAsStringAsync(), Is.EqualTo("7"));
            Assert.That(await data["bitid"].ReadAsStringAsync(), Is.EqualTo("3"));
            Assert.That(await data["setby"].ReadAsStringAsync(), Is.EqualTo("1"));
            Assert.That(await data["groupid"].ReadAsStringAsync(), Is.EqualTo("5"));
            Assert.That(await data["progressstat"].ReadAsStringAsync(), Is.EqualTo("Wins"));
            Assert.That(await data["progressmax"].ReadAsStringAsync(), Is.EqualTo("1"));
            Assert.That(await data["isarchived"].ReadAsStringAsync(), Is.EqualTo("true"));
            Assert.That(await data["hidden"].ReadAsStringAsync(), Is.EqualTo("true"));
            Assert.That(await data["displayname"].ReadAsStringAsync(), Does.Contain("Victory").And.Contain("Premier").And.Contain("TITLE"));
            Assert.That(await data["displaydesc"].ReadAsStringAsync(), Does.Contain("Gagner").And.Contain("DESCRIPTION"));
            state = Draft.Replace("First", "Victory");
            return """{"success":1,"statid":"7","bitid":3}""";
        });
        var editor = await client.ReadEditorAsync(default);
        var package = Compact(editor);
        var plan = new DefinitionPlan(package, editor, update: true);
        Assert.That(plan.Updates.Single().After, Is.EqualTo(plan.Updates.Single().Before with { DisplayName = "Victory" }));
        Assert.That(await SyncCommand.RunAsync(plan, client, plan.Fingerprint, default), Is.Zero);
        var repeat = new DefinitionPlan(package, await client.ReadEditorAsync(default), update: true);
        Assert.That(repeat.HasChanges, Is.False);
        Assert.That(repeat.Unchanged, Is.EqualTo(1));
        Assert.That(writes, Is.EqualTo(1));
    }

    [Test]
    public async Task FullDefinitionsCanChangeExplicitFlagsSetPermissionAndProgress()
    {
        var state = Draft;
        using var client = Client(() => state, async request =>
        {
            var data = Fields(request);
            Assert.That(await data["setby"].ReadAsStringAsync(), Is.EqualTo("0"));
            Assert.That(data.Keys, Has.None.EqualTo("progressstat"));
            Assert.That(data.Keys, Has.None.EqualTo("groupid"));
            Assert.That(data.Keys, Has.None.EqualTo("hidden"));
            Assert.That(data.Keys, Has.None.EqualTo("isarchived"));
            var result = System.Text.Json.Nodes.JsonNode.Parse(state)!;
            var bit = result["schema"]!["stats"]!["7"]!["bits"]!["3"]!.AsObject();
            bit["permission"] = "0";
            bit.Remove("groupid");
            bit.Remove("archived");
            bit["display"]!.AsObject().Remove("hidden");
            bit["progress"] = false;
            state = result.ToJsonString();
            return """{"success":1,"statid":7,"bitid":3}""";
        });
        var editor = await client.ReadEditorAsync(default);
        var row = new AchievementDefinition("FIRST", SteamAchievementPermission.Client, false, false, "", "", 0, 0, "First", "Win");
        var plan = new DefinitionPlan(new DefinitionPackage(123, [], [row]), editor, true);
        Assert.That(await SyncCommand.RunAsync(plan, client, plan.Fingerprint, default), Is.Zero);
    }

    [TestCase("Premier", "Lost translation")]
    [TestCase("old.jpg", "lost.jpg")]
    [TestCase("Unrelated", "Altered")]
    [TestCase("TITLE", "NEW_TITLE")]
    [TestCase("Victory", "First")]
    public async Task RejectsIncompleteOrUnrelatedChangesOnReadBack(string field, string changed)
    {
        var state = Draft;
        using var client = Client(() => state, _ =>
        {
            state = Draft.Replace("First", "Victory").Replace(field, changed);
            return Task.FromResult("""{"success":1,"statid":7,"bitid":3}""");
        });
        var editor = await client.ReadEditorAsync(default);
        var plan = new DefinitionPlan(Compact(editor), editor, update: true);
        await Assert.ThrowsAsync<InvalidDataException>(() => SyncCommand.RunAsync(plan, client, plan.Fingerprint, default));
    }

    [TestCase("""{"success":1,"statid":7}""")]
    [TestCase("""{"success":1,"statid":7,"bitid":0}""")]
    [TestCase("""{"success":1,"statid":7,"bitid":null}""")]
    [TestCase("""{"success":0,"statid":7,"bitid":3}""")]
    public async Task WrongOrMissingRecordIdsStopBeforeTheNextUpdate(string reply)
    {
        var writes = 0;
        using var client = Client(() => Draft, async request =>
        {
            writes++;
            Assert.That(await Fields(request)["bitid"].ReadAsStringAsync(), Is.EqualTo("3"));
            return reply;
        });
        var editor = await client.ReadEditorAsync(default);
        var package = Compact(editor);
        var second = editor.Draft.Achievements.Single(a => a.ApiName == "OTHER") with { Description = "Updated" };
        var plan = new DefinitionPlan(package with { Achievements = [.. package.Achievements, second] }, editor, true);
        await Assert.ThrowsAsync<InvalidDataException>(() => SyncCommand.RunAsync(plan, client, plan.Fingerprint, default));
        Assert.That(writes, Is.EqualTo(1));
    }

    [TestCase("null")]
    [TestCase("-1")]
    [TestCase("32")]
    [TestCase("03")]
    [TestCase("")]
    public async Task MissingOrAmbiguousBitKeyCannotFallBackToZero(string key)
    {
        using var client = Client(() => Draft.Replace("\"3\":", $"\"{key}\":"), _ => throw new AssertionException("Unexpected save"));
        await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadEditorAsync(default));
    }

    [TestCase("old.jpg", "old.jpg")]
    [TestCase("locked.jpg", "wrong.jpg")]
    [TestCase("Other", "Unrelated change")]
    public async Task SuccessfulHttpResponseAloneDoesNotVerifyAnIcon(string old, string replacement)
    {
        var state = Draft;
        using var client = Client(() => state, _ =>
        {
            state = Draft.Replace(old, replacement);
            return Task.FromResult("""{"success":1}""");
        });
        var editor = await client.ReadEditorAsync(default);
        var icon = new IconUpload("FIRST", false, "icon.jpg", "image/jpeg", [1, 2, 3]);
        var plan = new DefinitionPlan(Compact(editor, "First"), editor, true, [icon]);
        await Assert.ThrowsAsync<InvalidDataException>(() => SyncCommand.RunAsync(plan, client, plan.Fingerprint, default));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task IconBytesAreReviewedAndOnlyTheIntendedReferenceMayChange(bool locked)
    {
        var state = Draft;
        var writes = 0;
        var icon = new IconUpload("FIRST", locked, "icon.jpg", "image/jpeg", [1, 2, 3]);
        using var client = Client(() => state, async request =>
        {
            writes++;
            Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/images/uploadachievement"));
            var fields = Fields(request);
            Assert.That(await fields["appID"].ReadAsStringAsync(), Is.EqualTo("123"));
            Assert.That(await fields["statID"].ReadAsStringAsync(), Is.EqualTo("7"));
            Assert.That(await fields["bit"].ReadAsStringAsync(), Is.EqualTo("3"));
            Assert.That(await fields["requestType"].ReadAsStringAsync(), Is.EqualTo(locked ? "achievement_gray" : "achievement"));
            Assert.That(await fields["image"].ReadAsByteArrayAsync(), Is.EqualTo(icon.Bytes));
            state = Draft.Replace(locked ? "locked.jpg" : "old.jpg", "new.jpg");
            return """{"success":1}""";
        });
        var editor = await client.ReadEditorAsync(default);
        var source = Compact(editor, "First");
        var disabled = new DefinitionPlan(source, editor, false, [icon]);
        Assert.That(disabled.Conflicts, Has.Count.EqualTo(1));
        var plan = new DefinitionPlan(source, editor, true, [icon]);
        var replacement = new IconUpload("FIRST", locked, "icon.jpg", "image/jpeg", [3, 2, 1]);
        var changed = new DefinitionPlan(source, editor, true, [replacement]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => SyncCommand.RunAsync(changed, client, plan.Fingerprint, default));
        Assert.That(await SyncCommand.RunAsync(plan, client, null, default), Is.Zero);
        Assert.That(writes, Is.Zero);
        Assert.That(await SyncCommand.RunAsync(plan, client, plan.Fingerprint, default), Is.Zero);
        Assert.That(writes, Is.EqualTo(1));
    }
}
