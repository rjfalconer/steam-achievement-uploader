using System.Net;
using System.Text.Json;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader.Test;

public class RenameTests
{
    private const string Schema = """
        {
          "version":"1","gamename":"Test","stats":{
            "4":{"type":"INT","name":"Games","permission":"1"},
            "7":{"type":"ACHIEVEMENTS","bits":[
              {"name":"FIRST","permission":"1","display":{"hidden":"1","icon":"icon.jpg",
                 "name":{"token":"FIRST_NAME","english":"First","french":"Premier"},
                 "desc":{"token":"FIRST_DESC","english":"Play","french":"Jouer"}}},
              {"name":"SECOND","permission":"1","display":{
                 "name":{"token":"SECOND_NAME","english":"Second"},
                 "desc":{"token":"SECOND_DESC","english":"Again"}}}
            ]}
          }
        }
        """;

    private static EditorSchema Draft(string schema = Schema) =>
        new(123, JsonDocument.Parse(schema).RootElement, JsonDocument.Parse("""{"max_achievements":2}""").RootElement);

    private static readonly Dictionary<string, string> Map = new() { ["FIRST"] = "100", ["SECOND"] = "200" };
    private static readonly string Partial = Schema.Replace("FIRST", "100");
    private static readonly string Complete = Partial.Replace("SECOND", "200");

    [Test]
    public void ResumesOnlyOnTheSameRecordsEvenWhenAtTheLimit()
    {
        var plan = new RenamePlan(Draft(), Draft(Partial), Map);
        Assert.That(plan.Completed, Is.EqualTo(1));
        Assert.That(plan.Pending.Single(), Is.EqualTo(new Rename(new AchievementSlot("7", "1"), "SECOND", "200")));
        Assert.That(new RenamePlan(Draft(), Draft(Complete), Map).Pending, Is.Empty);
        Assert.That(plan.Fingerprint, Is.Not.EqualTo(new RenamePlan(Draft(), Draft(), Map).Fingerprint));
    }

    [TestCase("MISSING", "NEW")]
    [TestCase("FIRST", "second")]
    [TestCase("FIRST", "Games")]
    [TestCase("FIRST", "first")]
    [TestCase("FIRST", "")]
    [TestCase("FIRST", "NEW NAME")]
    public void RejectsInvalidMapping(string from, string to) =>
        Assert.Throws<InvalidDataException>(() => new RenamePlan(Draft(), Draft(), new Dictionary<string, string> { [from] = to }));

    [Test]
    public void RejectsDuplicateTargetsAndWrongApp()
    {
        var collision = new Dictionary<string, string>(Map) { ["SECOND"] = "100" };
        Assert.Throws<InvalidDataException>(() => new RenamePlan(Draft(), Draft(), collision));
        Assert.Throws<InvalidDataException>(() => new RenamePlan(Draft(), Draft() with { AppId = 345 }, Map));
    }

    [Test]
    public async Task RejectsDuplicateSources()
    {
        var temp = new FileInfo(Path.GetTempFileName());
        try
        {
            await File.WriteAllTextAsync(temp.FullName, """{"FIRST":"100","FIRST":"200"}""");
            await Assert.ThrowsAsync<JsonException>(() => DraftFiles.ReadAsync<Dictionary<string, string>>(temp, default));
        }
        finally { temp.Delete(); }
    }

    [TestCase("Premier", "Changed")]
    [TestCase("100_NAME", "REPLACED_NAME")]
    [TestCase("icon.jpg", "other.jpg")]
    [TestCase("Games", "RenamedStat")]
    [TestCase("\"7\"", "\"8\"")]
    [TestCase("\"100\"", "\"102\"")]
    public void RefusesMetadataDriftOrAChangedRecord(string from, string to) =>
        Assert.Throws<InvalidDataException>(() => new RenamePlan(Draft(), Draft(Partial.Replace(from, to)), Map));

    private static SteamApiClient Client(Func<HttpRequestMessage, Task<string>> respond) =>
        new(new SteamSession { AppId = "123", SessionId = "fixture", SteamLoginSecure = "fixture" },
            new StubHttpMessageHandler(async (request, _) =>
            {
                Assert.That(request.RequestUri!.GetLeftPart(UriPartial.Authority), Is.EqualTo("https://partner.steamgames.com"));
                var body = request.RequestUri.AbsolutePath switch
                {
                    "/achievements/ajaxgetappinfo/123" when request.Method == HttpMethod.Get =>
                        """{"success":1,"app":{"appid":"123"}}""",
                    "/achievements/ajaxgetstatsschema/123" when request.Method == HttpMethod.Get =>
                        """{"success":1,"limits":{"max_achievements":2},"schema":""" + await respond(request) + "}",
                    "/achievements/ajaxcreateorupdateachievement/123" when request.Method == HttpMethod.Post =>
                        await respond(request),
                    _ => throw new AssertionException("Unexpected request")
                };
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            }));

    [Test]
    public async Task DryRunAndUnreviewedPlanNeverWrite()
    {
        using var client = Client(request =>
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            return Task.FromResult(Schema);
        });
        await RenameCommand.RunAsync(client, Draft(), Map, null, default);
        var reviewed = new RenamePlan(Draft(), Draft(), Map).Fingerprint;
        var changed = new Dictionary<string, string>(Map) { ["SECOND"] = "300" };
        await Assert.ThrowsAsync<InvalidOperationException>(() => RenameCommand.RunAsync(client, Draft(), changed, reviewed, default));
        await Assert.ThrowsAsync<InvalidDataException>(() => RenameCommand.RunAsync(client, Draft() with { AppId = 999 }, Map, reviewed, default));
    }

    [Test]
    public async Task SendsBothIdsAndAllLanguagesThenVerifiesTheExactChange()
    {
        var pilot = new Dictionary<string, string> { ["FIRST"] = "100" };
        var calls = 0;
        using var client = Client(async request =>
        {
            if (request.Method == HttpMethod.Get) return calls == 0 ? Schema : Partial;
            calls++;
            var form = ((MultipartFormDataContent)request.Content!).ToDictionary(c => c.Headers.ContentDisposition!.Name!.Trim('"'));
            Assert.That(await form["statid"].ReadAsStringAsync(), Is.EqualTo("7"));
            Assert.That(await form["bitid"].ReadAsStringAsync(), Is.EqualTo("0"));
            Assert.That(await form["name"].ReadAsStringAsync(), Is.EqualTo("100"));
            Assert.That(await form["setby"].ReadAsStringAsync(), Is.EqualTo("1"));
            Assert.That(await form["hidden"].ReadAsStringAsync(), Is.EqualTo("true"));
            Assert.That(await form["displayname"].ReadAsStringAsync(), Does.Contain("Premier").And.Contain("100_NAME"));
            Assert.That(await form["displaydesc"].ReadAsStringAsync(), Does.Contain("Jouer").And.Contain("100_DESC"));
            return """{"success":1,"statid":7,"bitid":0}""";
        });
        await RenameCommand.RunAsync(client, Draft(), pilot, new RenamePlan(Draft(), Draft(), pilot).Fingerprint, default);
        Assert.That(calls, Is.EqualTo(1));
    }

    [Test]
    public async Task ConcurrentTranslationEditStopsBeforeTheSecondWrite()
    {
        var writes = 0;
        var verifiedFirst = false;
        using var client = Client(request =>
        {
            if (request.Method == HttpMethod.Post)
            {
                writes++;
                return Task.FromResult("""{"success":1,"statid":7,"bitid":0}""");
            }

            if (writes == 0) return Task.FromResult(Schema);
            if (verifiedFirst) return Task.FromResult(Partial.Replace("\"english\":\"Second\"", "\"english\":\"Second\",\"french\":\"Deuxième\""));
            verifiedFirst = true;
            return Task.FromResult(Partial);
        });
        var reviewed = new RenamePlan(Draft(), Draft(), Map).Fingerprint;
        await Assert.ThrowsAsync<InvalidDataException>(() => RenameCommand.RunAsync(client, Draft(), Map, reviewed, default));
        Assert.That(writes, Is.EqualTo(1));
    }

    [TestCase("""{"success":0}""")]
    [TestCase("""{"success":1,"statid":7,"bitid":1}""")]
    [TestCase("""{"success":1,"statid":7,"bitid":0}""")]
    public async Task StopsBeforeSecondSaveOnFailureWrongRecordOrFailedReadBack(string response)
    {
        var calls = 0;
        using var client = Client(request =>
        {
            if (request.Method == HttpMethod.Get) return Task.FromResult(Schema);
            calls++;
            return Task.FromResult(response);
        });
        var reviewed = new RenamePlan(Draft(), Draft(), Map).Fingerprint;
        await Assert.ThrowsAsync<InvalidDataException>(() => RenameCommand.RunAsync(client, Draft(), Map, reviewed, default));
        Assert.That(calls, Is.EqualTo(1));
    }
}
