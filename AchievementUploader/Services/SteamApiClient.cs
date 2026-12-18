using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

public partial class SteamApiClient : IDisposable
{
    private static readonly JsonSerializerOptions SnakeCaseJson = CreateJsonOptions(JsonNamingPolicy.SnakeCaseLower);
    private static readonly JsonSerializerOptions CamelCaseJson = CreateJsonOptions(JsonNamingPolicy.CamelCase);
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

    public record AchievementSummary(int StatId, int BitId, string ApiName);

    private record CreateAchievementResponse(AchievementSummary? Achievement, int Success);

    private record FetchAchievementsResponse(List<AchievementDetails>? Achievements);

    public async Task<AchievementSummary> CreateNewAchievementAsync(CancellationToken cancellationToken = default)
    {
        using var content = CreateSessionForm();
        using var response = await _httpClient.PostAsync($"apps/newachievement/{_session.AppId}", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<CreateAchievementResponse>(SnakeCaseJson, cancellationToken);
        return result is { Success: 1, Achievement: { } achievement }
            ? achievement
            : throw new InvalidDataException("Steamworks did not return the newly created achievement.");
    }

    public async Task<IDictionary<string, AchievementDetails>> FetchAchievementsAsync(CancellationToken cancellationToken = default)
    {
        using var content = CreateSessionForm();
        using var response = await _httpClient.PostAsync($"apps/fetchachievements/{_session.AppId}", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<FetchAchievementsResponse>(SnakeCaseJson, cancellationToken);
        return result?.Achievements?.ToDictionary(a => a.ApiName, StringComparer.Ordinal)
            ?? throw new InvalidDataException("Steamworks did not return an achievements list.");
    }

    public async Task<AchievementDetails?> FetchAchievementAsync(int statId, string bitId, CancellationToken cancellationToken = default)
    {
        var path = FormattableString.Invariant($"apps/fetchachievement/{_session.AppId}/{statId}/{Uri.EscapeDataString(bitId)}");
        using var content = CreateSessionForm();
        using var response = await _httpClient.PostAsync(path, content, cancellationToken);
        response.EnsureSuccessStatusCode();

        var json = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
        return json.Length == 0 || json == "\"achievement not found\""
            ? null
            : JsonSerializer.Deserialize<AchievementDetails>(json, SnakeCaseJson);
    }

    public async Task<bool> SaveAchievementAsync(
        Achievement achievement, int statId = 1, int bitId = 0, int permission = 0, CancellationToken cancellationToken = default)
    {
        var displayName = new { english = achievement.DisplayName, token = $"NEW_ACHIEVEMENT_{statId}_{bitId}_NAME" };
        var description = new { english = achievement.Description, token = $"NEW_ACHIEVEMENT_{statId}_{bitId}_DESC" };
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["statid"] = statId.ToString(CultureInfo.InvariantCulture),
            ["bitid"] = bitId.ToString(CultureInfo.InvariantCulture),
            ["apiname"] = achievement.Id,
            ["displayname"] = JsonSerializer.Serialize(displayName),
            ["description"] = JsonSerializer.Serialize(description),
            ["permission"] = permission.ToString(CultureInfo.InvariantCulture),
            ["hidden"] = achievement.Hidden ? "true" : "false",
            ["progressStat"] = string.IsNullOrWhiteSpace(achievement.LinkedStat) ? "-1" : achievement.LinkedStat,
            ["progressMin"] = achievement.MinStatValue.ToString(CultureInfo.InvariantCulture),
            ["progressMax"] = achievement.MaxStatValue.ToString(CultureInfo.InvariantCulture),
            ["sessionid"] = _session.SessionId,
        });

        using var response = await _httpClient.PostAsync($"apps/saveachievement/{_session.AppId}", content, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<SteamAchievementResponse>(CamelCaseJson, cancellationToken);
        return result is { Success: 1, Saved: true };
    }

    public async Task<ImageUploadResponse> UploadImageAsync(
        string imagePath, int statId, int bitId, bool isUnachieved = false, CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(_session.SessionId), "sessionid");
        form.Add(new StringContent(_session.AppId), "appID");
        form.Add(new StringContent(statId.ToString(CultureInfo.InvariantCulture)), "statID");
        form.Add(new StringContent(bitId.ToString(CultureInfo.InvariantCulture)), "bit");
        form.Add(new StringContent(isUnachieved ? "achievement_gray" : "achievement"), "requestType");

        using var imageContent = new StreamContent(File.OpenRead(imagePath));
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(imageContent, "image", Path.GetFileName(imagePath));

        using var response = await _httpClient.PostAsync("images/uploadachievement", form, cancellationToken);
        return response.IsSuccessStatusCode
            ? new ImageUploadResponse { Success = true }
            : new ImageUploadResponse { Error = $"Steamworks returned HTTP {(int)response.StatusCode}." };
    }

    private FormUrlEncodedContent CreateSessionForm()
    {
        return new FormUrlEncodedContent(new Dictionary<string, string> { ["sessionid"] = _session.SessionId });
    }

    private static JsonSerializerOptions CreateJsonOptions(JsonNamingPolicy namingPolicy)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = namingPolicy,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
        };
        options.AddNullFalseSupport();
        return options;
    }

    public void Dispose() => _httpClient.Dispose();
}
