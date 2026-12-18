using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

public partial class SteamApiClient
{
    internal async Task VerifyAppAsync(CancellationToken token)
    {
        var id = _session.AppId;
        var app = await RequestAsync($"achievements/ajaxgetappinfo/{id}", null, token);
        if (app.GetProperty("app").GetProperty("appid").ToString() != id)
        {
            throw new InvalidDataException($"Steamworks did not confirm AppID {id}.");
        }
    }

    internal async Task<SteamworksDraft> ReadDraftAsync(CancellationToken token) =>
        (await ReadEditorSchemaAsync(token)).Definitions();

    internal async Task<EditorSchema> ReadEditorSchemaAsync(CancellationToken token)
    {
        await VerifyAppAsync(token);
        var id = _session.AppId;
        var response = await RequestAsync($"achievements/ajaxgetstatsschema/{id}", null, token);
        return new EditorSchema(uint.Parse(id, CultureInfo.InvariantCulture), response.GetProperty("schema"), response.GetProperty("limits"));
    }

    internal async Task AddDefinitionsAsync(DefinitionPlan plan, CancellationToken token)
    {
        if (_session.AppId != plan.Desired.AppId.ToString(CultureInfo.InvariantCulture) || plan.Conflicts.Count != 0)
        {
            throw new InvalidOperationException("Cannot apply a conflicting plan or target another app.");
        }

        var maxId = plan.NewStats.Length == 0 ? 0 : await ReadMaxStatIdAsync(token);
        foreach (var stat in plan.NewStats)
        {
            Console.WriteLine($"Creating INT stat '{stat.ApiName}' in AppID {_session.AppId}.");
            maxId = await AddStatAsync(stat, maxId, token);
        }

        if (plan.NewStats.Length > 0)
        {
            await VerifyDraftAsync(plan.Desired, plan.NewAchievements, token);
        }

        foreach (var achievement in plan.NewAchievements)
        {
            Console.WriteLine($"Creating achievement '{achievement.ApiName}' in AppID {_session.AppId}.");
            await AddAchievementAsync(achievement, token);
        }

        if (plan.NewAchievements.Length > 0)
        {
            await VerifyDraftAsync(plan.Desired, [], token);
        }
    }

    internal async Task RenameAsync(EditorSchema backup, IReadOnlyDictionary<string, string> names,
        string? reviewed, CancellationToken token)
    {
        if (backup.AppId.ToString(CultureInfo.InvariantCulture) != _session.AppId)
        {
            throw new InvalidDataException("The backup belongs to another AppID.");
        }

        var live = await ReadEditorSchemaAsync(token);
        var plan = new RenamePlan(backup, live, names);
        var definitions = live.Definitions().Achievements.ToDictionary(a => a.ApiName, StringComparer.Ordinal);
        Console.WriteLine($"AppID {live.AppId} | {plan.Pending.Count} renames | {plan.Completed} already complete");
        foreach (var change in plan.Pending)
        {
            Console.WriteLine($"  {change.From} -> {change.To} (stat {change.Slot.StatId}, bit {change.Slot.BitId})");
        }

        if (reviewed is null)
        {
            Console.WriteLine("Dry run. No writes.");
            if (plan.Pending.Count > 0) Console.WriteLine($"To save these renames, repeat with --apply {plan.Fingerprint}");
            return;
        }

        if (reviewed != plan.Fingerprint)
        {
            throw new InvalidOperationException("The rename plan has changed. Review a fresh dry run.");
        }

        var expected = live.ComparableSchema();
        foreach (var change in plan.Pending)
        {
            token.ThrowIfCancellationRequested();
            var bit = change.Slot.Find(expected);
            change.Update(bit);
            var display = bit["display"]!;
            var row = definitions[change.From] with { ApiName = change.To };
            var saved = await SaveDefinitionAsync(row, display["name"]!.ToJsonString(), display["desc"]!.ToJsonString(),
                change.Slot, token);
            if (saved.GetProperty("statid").ToString() != change.Slot.StatId ||
                saved.GetProperty("bitid").ToString() != change.Slot.BitId)
            {
                throw new InvalidDataException($"Steamworks did not confirm the record for '{change.From}'. Re-read the draft before retrying.");
            }

            var actual = await ReadEditorSchemaAsync(token);
            RenamePlan.CheckState(expected, actual.ComparableSchema(), live, actual);
            Console.WriteLine($"Verified {change.From} -> {change.To}.");
            if (change != plan.Pending[^1]) await Task.Delay(TimeSpan.FromSeconds(1), token);
        }

        Console.WriteLine($"Verified the draft for AppID {live.AppId}. No changes published.");
    }

    private async Task VerifyDraftAsync(DefinitionPackage package, AchievementDefinition[] pending, CancellationToken token)
    {
        var remaining = new DefinitionPlan(package, await ReadDraftAsync(token));
        if (remaining.Conflicts.Count != 0 || remaining.NewStats.Length != 0 ||
            !remaining.NewAchievements.SequenceEqual(pending))
        {
            throw new InvalidDataException("Steamworks read-back differs from the requested definitions. Run a fresh dry run.");
        }
    }

    private async Task<int> ReadMaxStatIdAsync(CancellationToken token)
    {
        // The stat editor supplies this allocation cursor, which can exceed the last visible ID.
        var page = await _httpClient.GetStringAsync($"apps/stats/{_session.AppId}", token);
        var match = Regex.Match(page, """\bid\s*=\s*["']max_statid_used["'][^>]*>\s*([0-9]+)\s*<""",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (!match.Success || !int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var maxId))
        {
            throw new InvalidDataException("Steamworks did not return the stat allocation cursor. No stat created.");
        }

        return maxId;
    }

    private async Task<int> AddStatAsync(StatDefinition stat, int maxId, CancellationToken token)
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
            (created.TryGetProperty("name", out var name) && name.ToString() != $"stat_{id}"))
        {
            throw new InvalidDataException("Steamworks did not return a fresh stat ID. Check the draft before retrying.");
        }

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

        return next;
    }

    private async Task AddAchievementAsync(AchievementDefinition row, CancellationToken token)
    {
        var name = JsonSerializer.Serialize(new { token = row.ApiName + "_NAME", english = row.DisplayName });
        var description = JsonSerializer.Serialize(new { token = row.ApiName + "_DESC", english = row.Description });
        // Omit statid and bitid when adding a new achievement.
        var saved = await SaveDefinitionAsync(row, name, description, null, token);
        if (saved.RequiredInt("statid") <= 0 || saved.RequiredInt("bitid") < 0)
        {
            throw new InvalidDataException($"Steamworks did not confirm '{row.ApiName}'. Check the draft before retrying.");
        }
    }

    private async Task<JsonElement> SaveDefinitionAsync(AchievementDefinition row, string name, string description,
        AchievementSlot? existing, CancellationToken token)
    {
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

        return await RequestAsync($"achievements/ajaxcreateorupdateachievement/{_session.AppId}", form, token);
    }

    private async Task<JsonElement> RequestAsync(string path, HttpContent? form, CancellationToken token,
        bool requireSuccess = true)
    {
        using var response = form is null
            ? await _httpClient.GetAsync(path, token)
            : await _httpClient.PostAsync(path, form, token);
        if ((int)response.StatusCode is >= 300 and < 400 or 401 or 403 ||
            response.Content.Headers.ContentType?.MediaType == "text/html")
        {
            throw new InvalidDataException($"Check access to AppID {_session.AppId} and renew the Steamworks session. For a saved login, run login --app-id {_session.AppId}.");
        }

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        if (result.ValueKind != JsonValueKind.Object ||
            ((requireSuccess || result.TryGetProperty("success", out _)) && result.RequiredInt("success") != 1) ||
            (result.TryGetProperty("appid", out var app) && app.ToString() != _session.AppId))
        {
            throw new InvalidDataException($"Steamworks did not confirm the request for AppID {_session.AppId}.");
        }

        return result;
    }
}
