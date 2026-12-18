using System.Globalization;
using System.Text.Json;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

// The editor stores achievements as bits within numbered stats. These IDs belong to the
// destination app. Only the API names and definition fields participate in comparisons.
internal static class SteamworksDraftReader
{
    internal static SteamworksDraft Read(uint appId, JsonElement response)
    {
        var schema = response.GetProperty("schema");
        if (schema.TryGetProperty("appid", out var target) && target.ToString() != appId.ToString(CultureInfo.InvariantCulture))
        {
            throw new InvalidDataException($"Steamworks returned a different app's schema for AppID {appId}.");
        }

        var limit = response.GetProperty("limits").RequiredInt("max_achievements");
        var stats = new List<StatDefinition>();
        var achievements = new List<AchievementDefinition>();
        var sets = schema.TryGetProperty("groups", out var groups)
            ? Entries(groups).Select(entry => entry.Id).ToArray() : [];

        foreach (var (_, item) in Entries(schema.GetProperty("stats")))
        {
            var type = item.GetProperty("type").GetString();
            if (type == "ACHIEVEMENTS")
            {
                foreach (var (_, bit) in Entries(item.GetProperty("bits")))
                {
                    achievements.Add(ReadAchievement(bit));
                }

                continue;
            }

            if (type is not ("INT" or "FLOAT" or "AVGRATE"))
            {
                throw new InvalidDataException("Unexpected Steamworks stat type.");
            }

            item.TryGetProperty("display", out var display);
            // Preserve unrelated non-integer stats by name. They cannot match an INT request.
            stats.Add(new(item.GetProperty("name").GetString()!, item.Permission(), item.Flag("incrementonly"),
                type == "INT" ? item.OptionalInt("min") : null, type == "INT" ? item.OptionalInt("max") : null,
                type == "INT" ? item.OptionalInt("default") ?? 0 : 0, display.English("name"), type, item.Flag("aggregated"),
                type == "INT" ? item.OptionalInt("maxchange") : null));
        }

        return new(appId, limit, sets, stats.ToArray(), achievements.ToArray());
    }

    private static AchievementDefinition ReadAchievement(JsonElement bit)
    {
        bit.TryGetProperty("display", out var display);
        var name = bit.GetProperty("name").GetString()!;
        string stat = "";
        double min = 0, max = 0;
        if (bit.TryGetProperty("progress", out var progress) && progress.ValueKind is not (JsonValueKind.False or JsonValueKind.Null))
        {
            stat = progress.GetProperty("value").GetProperty("operand1").GetString()!;
            min = double.Parse(progress.Text("min_val"), CultureInfo.InvariantCulture);
            max = double.Parse(progress.Text("max_val"), CultureInfo.InvariantCulture);
        }

        return new(name, bit.Permission(), display.Flag("hidden"), bit.Flag("archived"), bit.Text("groupid"),
            stat, min, max, display.English("name"), display.English("desc"));
    }

    private static IEnumerable<(string Id, JsonElement Value)> Entries(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().Select((value, index) => (index.ToString(CultureInfo.InvariantCulture), value));
        }

        return element.EnumerateObject().Select(property => (property.Name, property.Value));
    }

    private static string English(this JsonElement element, string key)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(key, out var text))
        {
            return "";
        }

        return text.ValueKind == JsonValueKind.String ? text.GetString()! : text.Text("english");
    }

    private static string Text(this JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value)
            ? value.ToString() : "";

    private static SteamAchievementPermission Permission(this JsonElement element) => element.OptionalInt("permission") switch
    {
        null or 0 => SteamAchievementPermission.Client,
        1 => SteamAchievementPermission.GameServer,
        2 => SteamAchievementPermission.OfficialGameServer,
        _ => throw new InvalidDataException("Unrecognised permission in the Steamworks draft."),
    };

    private static bool Flag(this JsonElement element, string key) => element.Text(key) switch
    {
        "" or "0" or "False" or "false" => false,
        "1" or "True" or "true" => true,
        _ => throw new InvalidDataException($"Unexpected Steamworks flag '{key}'."),
    };

    private static int? OptionalInt(this JsonElement element, string key) =>
        element.Text(key) == "" ? null : element.RequiredInt(key);

    internal static int RequiredInt(this JsonElement element, string key) =>
        int.TryParse(element.Text(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number : throw new InvalidDataException($"Missing or invalid Steamworks field '{key}'.");
}
