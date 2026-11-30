using System.Net;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader.Test;

public class SteamApiClientTests
{
    private static readonly SteamSession Session = new()
    {
        AppId = "123",
        SessionId = "fixture-session",
        SteamLoginSecure = "fixture-login",
    };

    [Test]
    public async Task SaveEncodesAllFieldsAndChecksTheResult()
    {
        using var client = new SteamApiClient(Session, new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(request.RequestUri?.AbsoluteUri, Is.EqualTo("https://partner.steamgames.com/apps/saveachievement/123"));
            Assert.That(request.Content?.Headers.ContentType?.MediaType, Is.EqualTo("application/x-www-form-urlencoded"));
            var form = await request.Content!.ReadAsStringAsync(cancellationToken);
            Assert.That(form.Split('&'), Does.Contain("progressStat=Time+%26+distance"));
            return JsonResponse("""{"success":1,"saved":true}""");
        }));

        Assert.That(await client.SaveAchievementAsync(new Achievement { Id = "ACH_TRAVEL", LinkedStat = "Time & distance" }), Is.True);
    }

    [Test]
    public async Task FetchAcceptsStringIdsAndFalseProgress()
    {
        using var client = new SteamApiClient(Session, new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(
            """{"achievements":[{"api_name":"ACH_TRAVEL","stat_id":"23","bit_id":"2","progress":false}]}"""))));

        var achievement = (await client.FetchAchievementsAsync())["ACH_TRAVEL"];

        Assert.That(achievement.StatId, Is.EqualTo(23));
        Assert.That(achievement.BitId, Is.EqualTo(2));
        Assert.That(achievement.ProgressDetails.Item, Is.Null);
    }

    [Test]
    public async Task CreateRejectsMissingAchievementFromSuccessfulHttpResponse()
    {
        using var client = new SteamApiClient(Session, new StubHttpMessageHandler(
            (_, _) => Task.FromResult(JsonResponse("""{"success":1}"""))));

        await Assert.ThrowsAsync<InvalidDataException>(() => client.CreateNewAchievementAsync());
    }

    private static HttpResponseMessage JsonResponse(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
}
