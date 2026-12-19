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
    public void RejectsZeroAppId() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PortalSession.Create(0, "id", "fixture", "invalid"));

    [TestCase(401, null)]
    [TestCase(302, "/login/?goto=private")]
    [TestCase(302, "https://login.steampowered.com/?private")]
    public async Task OnlyAuthenticationFailuresRecommendRenewingTheSession(int code, string? location)
    {
        var error = await ReadFailure(code, "text/html", location);
        Assert.That(error.HttpRequestError, Is.EqualTo(HttpRequestError.UserAuthenticationError));
        Assert.That(error.Message, Does.Contain("login --app-id 123"));
    }

    [TestCase(504, "text/html", "temporarily unavailable")]
    [TestCase(503, "application/json", "temporarily unavailable")]
    [TestCase(408, "text/html", "timed out")]
    [TestCase(429, "text/html", "Too many requests")]
    [TestCase(403, "text/html", "permissions")]
    [TestCase(404, "text/html", "HTTP 404")]
    [TestCase(302, "text/html", "HTTP 302")]
    [TestCase(302, "text/html", "HTTP 302", "https://example.org/login/?private")]
    [TestCase(302, "text/html", "HTTP 302", "/maintenance?private")]
    public async Task ServiceAndAccessFailuresDoNotRecommendSignIn(int code, string mediaType,
        string expected, string? location = null)
    {
        var error = await ReadFailure(code, mediaType, location);
        Assert.That(error.HttpRequestError, Is.Not.EqualTo(HttpRequestError.UserAuthenticationError));
        Assert.That(error.Message, Does.Contain($"HTTP {code}").And.Contain(expected));
        Assert.That(error.Message, Does.Not.Match("(?i)login|sign[ -]in|renew"));
    }

    private static async Task<HttpRequestException> ReadFailure(int code, string mediaType, string? location)
    {
        var session = PortalSession.Create(123, "id", "fixture", "invalid");
        var count = 0;
        using var client = new SteamApiClient(session, new StubHttpMessageHandler((_, _) =>
        {
            count++;
            var body = code == 504 ? "<html>Something Went Wrong. E504 L2. private</html>" : "private";
            var response = new HttpResponseMessage((HttpStatusCode)code)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, mediaType),
                ReasonPhrase = "private"
            };
            if (location is not null) response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return Task.FromResult(response);
        }));
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.ReadEditorAsync(default));
        Assert.That(error!.StatusCode, Is.EqualTo((HttpStatusCode)code));
        Assert.That(error.Message, Does.Not.Contain("private"));
        Assert.That(count, Is.EqualTo(1));
        return error;
    }

    [Test]
    public async Task UnexpectedHtmlIsNotEvidenceOfAnExpiredSession()
    {
        var session = PortalSession.Create(123, "id", "fixture", "invalid");
        using var client = new SteamApiClient(session, new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("private", System.Text.Encoding.UTF8, "text/html")
            })));
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => client.VerifyAppAsync(default));
        Assert.That(error!.Message, Does.Contain("HTML").And.Not.Contain("login").And.Not.Contain("private"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GatewayTimeoutStopsStatAllocationWithoutRetrying(bool saving)
    {
        var attempts = 0;
        var session = PortalSession.Create(123, "id", "fixture", "invalid");
        using var client = new SteamApiClient(session, new StubHttpMessageHandler((request, _) =>
        {
            Assert.That(request.Method, Is.EqualTo(saving ? HttpMethod.Post : HttpMethod.Get));
            attempts++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.GatewayTimeout)
            {
                Content = new StringContent("private", System.Text.Encoding.UTF8, "text/html")
            });
        }));
        var error = await Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            if (saving) await client.AllocateStatAsync(1, default);
            else await client.ReadMaxStatIdAsync(default);
        });
        Assert.That(error!.StatusCode, Is.EqualTo(HttpStatusCode.GatewayTimeout));
        Assert.That(error.Message, Does.Contain("temporarily unavailable").And.Not.Contain("private"));
        Assert.That(attempts, Is.EqualTo(1));
    }

#if WINDOWS
    [TestCase(504, null, "temporarily unavailable")]
    [TestCase(403, null, "permissions")]
    [TestCase(302, "/login/?goto=private", "requires sign-in")]
    public async Task SignInWindowExplainsTheVerificationFailure(int code, string? location, string expected)
    {
        var error = await ReadFailure(code, "text/html", location);
        var message = SteamworksSignIn.VerificationError(error, 123);
        Assert.That(message, Does.Contain(expected).And.Not.Contain("private").And.Not.Contain("login --app-id"));
    }

    [Test]
    public void SignInWindowDistinguishesNetworkFailuresFromMissingCredentials()
    {
        var connection = SteamworksSignIn.VerificationError(new HttpRequestException("private"), 123);
        var timeout = SteamworksSignIn.VerificationError(new TaskCanceledException("private"), 123);
        Assert.That(connection, Does.Contain("connection").And.Not.Contain("private"));
        Assert.That(timeout, Does.Contain("timed out").And.Not.Contain("private"));
    }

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
