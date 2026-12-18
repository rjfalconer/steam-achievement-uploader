using System.Net;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader.Test;

public class PortalSessionTests
{
    [Test]
    public async Task BrowserCookiesAreEncodedExactlyOnceForThePartnerHost()
    {
        var session = PortalSession.Create(123, "id", "fixture%7C%7Ctest%252B", "invalid");
        using var client = new SteamApiClient(session, new StubHttpMessageHandler((request, _) =>
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(request.RequestUri!.AbsoluteUri, Is.EqualTo("https://partner.steamgames.com/achievements/ajaxgetappinfo/123"));
            Assert.That(request.Headers.GetValues("Cookie").Single(), Is.EqualTo("sessionid=id; steamLoginSecure=fixture%7C%7Ctest%252B"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"success":1,"app":{"appid":"123"}}""")
            });
        }));
        await client.VerifyAppAsync(default);
    }

    [TestCase(null, "fixture")]
    [TestCase("id", "")]
    [TestCase("id;invalid", "fixture")]
    [TestCase("id", "fixture%0Ainvalid")]
    [TestCase("id", "fixture%3Binjected")]
    public void RejectsMissingOrMalformedCredentialsWithoutEchoingThem(string? id, string? secure)
    {
        var error = Assert.Throws<InvalidOperationException>(() => PortalSession.Create(123, id, secure, "invalid"));
        Assert.That(error!.Message, Is.EqualTo("invalid"));
    }

    [Test]
    public void DirectUploadRequiresAnExplicitAndUnambiguousSource()
    {
        Assert.Throws<ArgumentException>(() => PortalSession.ForUpload(123, true, "fixture", null));
        Assert.Throws<ArgumentException>(() => PortalSession.ForUpload(123, true, null, "fixture"));
        Assert.Throws<InvalidOperationException>(() => PortalSession.ForUpload(123, false, null, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => PortalSession.ForUpload(0, false, "id", "fixture"));
        Assert.That(PortalSession.ForUpload(123, false, "id", "fixture").AppId, Is.EqualTo("123"));
    }

    [TestCase(302)]
    [TestCase(403)]
    [TestCase(200)]
    public async Task ExpiredOrUnauthorisedSessionStopsBeforeReadingTheSchema(int code)
    {
        var session = PortalSession.Create(123, "id", "fixture", "invalid");
        var count = 0;
        using var client = new SteamApiClient(session, new StubHttpMessageHandler((_, _) =>
        {
            count++;
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)code)
            {
                Content = new StringContent("private", System.Text.Encoding.UTF8, "text/html")
            });
        }));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadDraftAsync(default));
        Assert.That(error!.Message, Does.Contain("login --app-id 123").And.Not.Contain("private"));
        Assert.That(count, Is.EqualTo(1));
    }

#if WINDOWS
    [Test]
    public void CompiledEntryPointRunsOnTheSingleThreadedApartmentRequiredByWebView2()
    {
        var entryPoint = typeof(Program).Assembly.EntryPoint!;
        Assert.That(entryPoint.IsDefined(typeof(STAThreadAttribute), false), Is.True);
    }

    [TestCase("https://partner.steamgames.com/apps/achievements/123", true)]
    [TestCase("https://login.steampowered.com/", true)]
    [TestCase("http://partner.steamgames.com/", false)]
    [TestCase("https://partner.steamgames.com.example.org/", false)]
    [TestCase("https://partner.steamgames.com:4430/", false)]
    [TestCase("https://other@partner.steamgames.com/", false)]
    [TestCase("file:///example", false)]
    public void RestrictsTopLevelNavigation(string url, bool expected) =>
        Assert.That(SteamworksSignIn.Allowed(url), Is.EqualTo(expected));

    [Test]
    public void ProtectedSessionIsBoundToTheAppAndCanBeForgottenIndependently()
    {
        var directory = Directory.CreateTempSubdirectory();
        var store = new WindowsSessionStore(directory.FullName);
        try
        {
            var session = PortalSession.Create(123, "id", "private-fixture-value", "invalid");
            Assert.Throws<InvalidOperationException>(() => store.Save(456, session));
            store.Save(123, session);
            Assert.That(store.Read(123).SteamLoginSecure, Is.EqualTo(session.SteamLoginSecure));
            var file = directory.GetFiles().Single();
            Assert.That(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file.FullName)), Does.Not.Contain("private-fixture-value"));
            file.CopyTo(Path.Combine(directory.FullName, "456.dpapi"));
            Assert.Throws<InvalidOperationException>(() => store.Read(456));
            store.Save(456, PortalSession.Create(456, "id", "second", "invalid"));
            store.Forget(123);
            Assert.Throws<InvalidOperationException>(() => store.Read(123));
            Assert.That(store.Read(456).SteamLoginSecure, Is.EqualTo("second"));
            File.WriteAllBytes(Path.Combine(directory.FullName, "456.dpapi"), [1, 2]);
            Assert.Throws<InvalidOperationException>(() => store.Read(456));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
#endif
}
