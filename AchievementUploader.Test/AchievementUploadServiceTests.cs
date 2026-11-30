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
        await Assert.ThrowsAsync<InvalidDataException>(
            () => service.ProcessAchievementsAsync([new Achievement { Id = "folder/icon" }]));
    }

    private static SteamApiClient Client(HttpMessageHandler handler)
        => new(new SteamSession { AppId = "123", SessionId = "fixture-session", SteamLoginSecure = "fixture-login" }, handler);
}
