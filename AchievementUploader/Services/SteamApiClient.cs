using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

internal sealed class SteamApiClient : IDisposable
{
    internal uint AppId { get; }
    private readonly HttpClient _httpClient;
    private readonly SteamSession _session;

    public SteamApiClient(SteamSession session)
        : this(session, new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = false,
            UseCookies = false,
        })
    {
    }

    internal SteamApiClient(SteamSession session, HttpMessageHandler handler)
    {
        if (!uint.TryParse(session.AppId, NumberStyles.None, CultureInfo.InvariantCulture, out var appId) || appId == 0)
        {
            throw new ArgumentException("A Steam app ID must be a positive integer.", nameof(session));
        }

        AppId = appId;
        _session = session;
        _httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://partner.steamgames.com") };
        var headers = _httpClient.DefaultRequestHeaders;
        headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        headers.Add("Origin", "https://partner.steamgames.com");
        headers.Add("Sec-Fetch-Site", "same-origin");
        headers.Add("Sec-Fetch-Mode", "cors");
        headers.Add("Sec-Fetch-Dest", "empty");
        headers.Referrer = new Uri(_httpClient.BaseAddress, $"apps/achievements/{session.AppId}");
        headers.Add("Cookie", $"sessionid={session.SessionId}; steamLoginSecure={Uri.EscapeDataString(session.SteamLoginSecure)}");
    }

    internal async Task VerifyAppAsync(CancellationToken token)
    {
        var id = _session.AppId;
        var app = await RequestAsync($"achievements/ajaxgetappinfo/{id}", null, token);
        if (app.GetProperty("app").GetProperty("appid").ToString() != id)
        {
            throw new InvalidDataException($"Steamworks did not confirm AppID {id}.");
        }
    }

    internal async Task<EditorState> ReadEditorAsync(CancellationToken token)
    {
        await VerifyAppAsync(token);
        var response = await RequestAsync($"achievements/ajaxgetstatsschema/{_session.AppId}", null, token);
        return new EditorState(new EditorSchema(AppId, response.GetProperty("schema"), response.GetProperty("limits")));
    }

    internal async Task<int> ReadMaxStatIdAsync(CancellationToken token)
    {
        // The stat editor supplies this allocation cursor, which can exceed the last visible ID.
        using var response = await _httpClient.GetAsync($"apps/stats/{_session.AppId}", token);
        CheckResponse(response);
        var page = await response.Content.ReadAsStringAsync(token);
        var match = Regex.Match(page, """\bid\s*=\s*["']max_statid_used["'][^>]*>\s*([0-9]+)\s*<""",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (!match.Success || !int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var maxId))
        {
            throw new InvalidDataException("Steamworks did not return the stat allocation cursor. No stat created.");
        }

        return maxId;
    }

    internal async Task<(int Id, int Cursor)> AllocateStatAsync(int maxId, CancellationToken token)
    {
        using var create = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["sessionid"] = _session.SessionId,
            ["maxstatid"] = maxId.ToString(CultureInfo.InvariantCulture)
        });
        var result = await RequestAsync($"apps/newstat/{_session.AppId}", create, token, requireSuccess: false);
        var created = result.GetProperty("stat");
        var id = created.RequiredInt("stat_id");
        var next = result.RequiredInt("maxstatid");
        if (id <= maxId || next < id ||
            !created.TryGetProperty("name", out var name) || name.ToString() != $"stat_{id}")
        {
            throw new InvalidDataException("Steamworks did not return a fresh stat ID. Check the draft before retrying.");
        }

        return (id, next);
    }

    internal async Task SaveStatAsync(StatDefinition stat, int id, CancellationToken token)
    {
        using var save = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["sessionid"] = _session.SessionId,
            ["statid"] = id.ToString(CultureInfo.InvariantCulture),
            ["stattype"] = "INT",
            ["apiname"] = stat.ApiName,
            ["permission"] = ((int)stat.Permission).ToString(CultureInfo.InvariantCulture),
            ["incrementonly"] = stat.IncrementOnly ? "true" : "false",
            ["maxchange"] = "",
            ["min"] = stat.Min?.ToString(CultureInfo.InvariantCulture) ?? "",
            ["max"] = stat.Max?.ToString(CultureInfo.InvariantCulture) ?? "",
            ["windowsize"] = "",
            ["default"] = stat.Default.ToString(CultureInfo.InvariantCulture),
            ["aggregated"] = "false",
            ["displayname"] = stat.DisplayName
        });
        var saved = await RequestAsync($"apps/savestat/{_session.AppId}", save, token, requireSuccess: false);
        if (saved.GetProperty("saved").ToString() is not ("True" or "1") ||
            saved.GetProperty("stat").RequiredInt("stat_id") != id ||
            saved.GetProperty("stat").GetProperty("name").GetString() != stat.ApiName)
        {
            throw new InvalidDataException($"Check the partially created stat {id} before retrying.");
        }
    }

    internal async Task<AchievementSlot> SaveAchievementAsync(AchievementDefinition row, AchievementSlot? existing,
        JsonObject? bit, CancellationToken token)
    {
        var name = bit?["display"]?["name"]?.ToJsonString()
            ?? JsonSerializer.Serialize(new { token = row.ApiName + "_NAME", english = row.DisplayName });
        var description = bit?["display"]?["desc"]?.ToJsonString()
            ?? JsonSerializer.Serialize(new { token = row.ApiName + "_DESC", english = row.Description });
        using var form = new MultipartFormDataContent();
        void Add(string key, string value) => form.Add(new StringContent(value), key);
        Add("sessionid", _session.SessionId);
        if (existing is not null)
        {
            Add("statid", existing.StatId);
            Add("bitid", existing.BitId);
        }

        Add("name", row.ApiName);
        Add("setby", ((int)row.Permission).ToString(CultureInfo.InvariantCulture));
        Add("displayname", name);
        Add("displaydesc", description);
        if (row.SetId != "") Add("groupid", row.SetId);
        if (row.Spoiler) Add("hidden", "true");
        if (row.Archived) Add("isarchived", "true");
        if (row.ProgressStat != "")
        {
            Add("progressstat", row.ProgressStat);
            Add("progressmin", row.ProgressMin.ToString(CultureInfo.InvariantCulture));
            Add("progressmax", row.ProgressMax.ToString(CultureInfo.InvariantCulture));
        }

        var saved = await RequestAsync($"achievements/ajaxcreateorupdateachievement/{_session.AppId}", form, token);
        if (!saved.TryGetProperty("statid", out var stat) || !saved.TryGetProperty("bitid", out var id))
        {
            throw new InvalidDataException("Steamworks did not return both achievement IDs.");
        }

        var slot = new AchievementSlot(stat.ToString(), id.ToString());
        slot.Validate();
        if (existing is not null && existing != slot)
        {
            throw new InvalidDataException($"Steamworks did not confirm the record for '{row.ApiName}'. Check the draft before retrying.");
        }

        return slot;
    }

    internal async Task UploadIconAsync(IconUpload icon, AchievementSlot slot, CancellationToken token)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(_session.SessionId), "sessionid");
        form.Add(new StringContent(_session.AppId), "appID");
        form.Add(new StringContent(slot.StatId), "statID");
        form.Add(new StringContent(slot.BitId), "bit");
        form.Add(new StringContent(icon.Locked ? "achievement_gray" : "achievement"), "requestType");
        var image = new ByteArrayContent(icon.Bytes);
        image.Headers.ContentType = new MediaTypeHeaderValue(icon.MediaType);
        form.Add(image, "image", icon.FileName);
        await RequestAsync("images/uploadachievement", form, token);
    }

    private void CheckResponse(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;

        var code = (int)response.StatusCode;
        if (code == 401 || (code is 301 or 302 or 303 or 307 or 308 && IsSignInRedirect(response.Headers.Location)))
        {
            throw new HttpRequestException(HttpRequestError.UserAuthenticationError,
                $"Steamworks requires sign-in (HTTP {code}). For a saved login, run login --app-id {AppId}.",
                statusCode: response.StatusCode);
        }

        throw new HttpRequestException(SteamworksPortal.HttpError(code, AppId), null, response.StatusCode);
    }

    private bool IsSignInRedirect(Uri? location) =>
        location is not null && Uri.TryCreate(_httpClient.BaseAddress, location, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        (uri.IdnHost == "login.steampowered.com" ||
         (uri.IdnHost == _httpClient.BaseAddress!.IdnHost && uri.AbsolutePath.TrimEnd('/') == "/login"));

    private async Task<JsonElement> RequestAsync(string path, HttpContent? form, CancellationToken token,
        bool requireSuccess = true)
    {
        using var response = form is null
            ? await _httpClient.GetAsync(path, token)
            : await _httpClient.PostAsync(path, form, token);
        CheckResponse(response);
        if (string.Equals(response.Content.Headers.ContentType?.MediaType, "text/html", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Steamworks returned an unexpected HTML page instead of JSON. Check the portal and try again later.");
        }

        var result = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        if (result.ValueKind != JsonValueKind.Object ||
            ((requireSuccess || result.TryGetProperty("success", out _)) && result.RequiredInt("success") != 1) ||
            (result.TryGetProperty("appid", out var app) && app.ToString() != _session.AppId))
        {
            throw new InvalidDataException($"Steamworks did not confirm the request for AppID {_session.AppId}.");
        }

        return result;
    }

    public void Dispose() => _httpClient.Dispose();
}
