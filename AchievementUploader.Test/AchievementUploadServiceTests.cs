using System.Net;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader.Test;

public class AchievementUploadServiceTests
{
    [Test]
    public async Task ARejectedSaveMakesTheBatchFail()
    {
        var requests = new List<string>();
        using var steamClient = Client(new StubHttpMessageHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            requests.Add(path);
            var json = path.EndsWith("/fetchachievements/123", StringComparison.Ordinal)
                ? """{"achievements":[{"api_name":"ACH_WIN","stat_id":12,"bit_id":3,"progress":false}]}"""
                : """{"success":0,"saved":false}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            });
        }));

        var service = new AchievementUploadService(steamClient, "fixture-images");
        Assert.That(await service.ProcessAchievementsAsync([new Achievement { Id = "ACH_WIN" }]), Is.False);
        Assert.That(requests, Is.EqualTo(new[] { "/apps/fetchachievements/123", "/apps/saveachievement/123" }));
    }

    [Test]
    public async Task InvalidIconNameStopsBeforeAnyRequests()
    {
        using var steamClient = Client(new StubHttpMessageHandler((_, _) => throw new AssertionException("Unexpected HTTP request.")));
        var service = new AchievementUploadService(steamClient, "fixture-images");
        Assert.That(await service.ProcessAchievementsAsync([new Achievement { Id = "folder/icon" }]), Is.False);
    }

    [Test]
    public async Task BlankRowDoesNotBlockUpdatesAndRepeatedNamesReuseTheDraft()
    {
        var requests = new List<string>();
        var saves = new List<string>();
        using var steamClient = Client(new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            requests.Add(path);
            if (path == "/apps/saveachievement/123")
            {
                saves.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            }

            var json = path switch
            {
                "/apps/fetchachievements/123" => """{"achievements":[]}""",
                "/apps/newachievement/123" => """{"success":1,"achievement":{"stat_id":12,"bit_id":3,"api_name":""}}""",
                _ => """{"success":1,"saved":true}""",
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            };
        }));

        var service = new AchievementUploadService(steamClient, "fixture-images");
        Assert.That(await service.ProcessAchievementsAsync(
            [new Achievement(), new Achievement { Id = "ACH_WIN." }, new Achievement { Id = "ACH_WIN." }]), Is.False);
        Assert.That(requests, Is.EqualTo(new[]
        {
            "/apps/fetchachievements/123", "/apps/newachievement/123", "/apps/saveachievement/123", "/apps/saveachievement/123",
        }));
        Assert.That(saves, Has.Count.EqualTo(2));
        Assert.That(saves.All(save => save.Contains("statid=12&bitid=3&apiname=ACH_WIN.", StringComparison.Ordinal)), Is.True);
    }

    private static SteamApiClient Client(HttpMessageHandler handler)
        => new(new SteamSession { AppId = "123", SessionId = "fixture-session", SteamLoginSecure = "fixture-login" }, handler);
}
