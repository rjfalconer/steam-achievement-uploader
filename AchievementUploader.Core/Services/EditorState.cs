using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

// Backups keep the portal representation. Both workflows open it through the same
// checked index, retaining the complete schema alongside the comparison fields.
internal sealed record EditorSchema(uint AppId, JsonElement Schema, JsonElement Limits);

internal sealed record AchievementSlot(string StatId, string BitId)
{
    internal JsonObject Find(JsonObject root) =>
        root["stats"]?[StatId]?["bits"]?[BitId] as JsonObject
        ?? throw new InvalidDataException($"Missing achievement record {StatId}/{BitId}.");

    internal void Validate()
    {
        EditorState.StatNumber(StatId);
        if (!int.TryParse(BitId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
            id is < 0 or > 31 || id.ToString(CultureInfo.InvariantCulture) != BitId)
        {
            throw new InvalidDataException("Missing or invalid Steamworks bit ID.");
        }
    }
}

internal sealed class EditorState
{
    internal EditorSchema Source { get; }
    internal JsonObject Root { get; }
    internal SteamworksDraft Draft { get; }
    internal int HighestId { get; }
    internal Dictionary<string, AchievementSlot> Slots { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, StatDefinition> Stats { get; } = new(StringComparer.Ordinal);

    internal EditorState(EditorSchema source)
    {
        Source = source;
        Root = JsonSerializer.SerializeToNode(source.Schema)!.AsObject();
        if (source.AppId == 0 || (Root["appid"] is { } target && target.ToString() != source.AppId.ToString(CultureInfo.InvariantCulture)))
        {
            throw new InvalidDataException($"Steamworks returned a different app's schema for AppID {source.AppId}.");
        }

        var limit = source.Limits.RequiredInt("max_achievements");
        Root.Remove("version");
        if (Root["stats"] is JsonArray { Count: 0 }) Root["stats"] = new JsonObject();
        if (Root["stats"] is not JsonObject stats)
        {
            throw new InvalidDataException("Expected explicit Steamworks stat IDs.");
        }

        var groups = Root["groups"] switch
        {
            null => [],
            JsonArray array => Enumerable.Range(0, array.Count).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray(),
            JsonObject obj => obj.Select(g => g.Key).ToArray(),
            _ => throw new InvalidDataException("Invalid Steamworks sets.")
        };
        if (groups.Length == 0) Root.Remove("groups");

        var names = new HashSet<string>(DefinitionRules.NameComparer);
        var achievements = new List<AchievementDefinition>();
        foreach (var (id, item) in stats)
        {
            HighestId = Math.Max(HighestId, StatNumber(id));
            if (item is not JsonObject stat) throw new InvalidDataException($"Invalid Steamworks stat {id}.");
            var type = Text(stat, "type");
            if (type == "ACHIEVEMENTS")
            {
                foreach (var (bitId, value) in Bits(stat))
                {
                    var slot = new AchievementSlot(id, bitId);
                    slot.Validate();
                    if (value is not JsonObject bit) throw new InvalidDataException("Missing achievement data.");
                    var row = ReadAchievement(bit);
                    DefinitionRules.AddName(names, row.ApiName);
                    Slots.Add(row.ApiName, slot);
                    achievements.Add(row);
                }
            }
            else
            {
                if (type is not ("INT" or "FLOAT" or "AVGRATE")) throw new InvalidDataException("Unexpected Steamworks stat type.");
                var name = Text(stat, "name");
                DefinitionRules.AddName(names, name);
                int? Number(string field) => type != "INT" || Text(stat, field) == "" ? null
                    : int.Parse(Text(stat, field), CultureInfo.InvariantCulture);
                Stats.Add(id, new(name, Permission(stat), Flag(stat, "incrementonly"), Number("min"), Number("max"),
                    Number("default") ?? 0, English(stat["display"], "name"), type, Flag(stat, "aggregated"), Number("maxchange")));
            }
        }

        Draft = new(source.AppId, limit, groups, Stats.Values.ToArray(), achievements.ToArray());
    }

    internal static int StatNumber(string id) =>
        int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
        number > 0 && number.ToString(CultureInfo.InvariantCulture) == id
            ? number : throw new InvalidDataException("Missing or invalid Steamworks stat ID.");

    private static JsonObject Bits(JsonObject stat)
    {
        // Steam sends consecutive bit IDs as array indices and sparse IDs as object keys.
        if (stat["bits"] is JsonArray array)
        {
            var indexed = new JsonObject();
            for (var i = 0; i < array.Count; i++)
            {
                indexed.Add(i.ToString(CultureInfo.InvariantCulture), array[i]?.DeepClone());
            }

            stat["bits"] = indexed;
        }

        return stat["bits"] as JsonObject ?? throw new InvalidDataException("Missing achievement IDs.");
    }

    private static AchievementDefinition ReadAchievement(JsonObject bit)
    {
        var name = Text(bit, "name");
        var display = bit["display"];
        string stat = "";
        double min = 0, max = 0;
        if (bit["progress"] is { } progress && progress.GetValueKind() != JsonValueKind.False)
        {
            var expression = progress["value"];
            stat = Text(expression, "operand1");
            if (Text(expression, "operation") != "statvalue" || string.IsNullOrWhiteSpace(stat))
            {
                throw new InvalidDataException($"Unsupported progress expression for '{name}'.");
            }

            min = double.Parse(Text(progress, "min_val"), CultureInfo.InvariantCulture);
            max = double.Parse(Text(progress, "max_val"), CultureInfo.InvariantCulture);
            if (!double.IsFinite(min) || !double.IsFinite(max) || min >= max)
            {
                throw new InvalidDataException($"Invalid progress bounds for '{name}'.");
            }
        }

        return new(name, Permission(bit), Flag(display, "hidden"), Flag(bit, "archived"), Text(bit, "groupid"),
            stat, min, max, English(display, "name"), English(display, "desc"));
    }

    private static string English(JsonNode? display, string key) =>
        display is JsonObject obj && obj[key] is JsonValue value ? value.GetValue<string>() : Text(display?[key], "english");

    private static string Text(JsonNode? node, string key) => node is JsonObject obj ? obj[key]?.ToString() ?? "" : "";

    private static SteamAchievementPermission Permission(JsonObject item) => Text(item, "permission") switch
    {
        "" or "0" => SteamAchievementPermission.Client,
        "1" => SteamAchievementPermission.GameServer,
        "2" => SteamAchievementPermission.OfficialGameServer,
        _ => throw new InvalidDataException("Unrecognised permission in the Steamworks draft."),
    };

    private static bool Flag(JsonNode? node, string key) => Text(node, key) switch
    {
        "" or "0" or "False" or "false" => false,
        "1" or "True" or "true" => true,
        _ => throw new InvalidDataException($"Unexpected Steamworks flag '{key}'."),
    };

    internal JsonObject EditableBit(AchievementSlot slot)
    {
        var bit = slot.Find(Root);
        if (bit["display"]?["name"] is not JsonObject || bit["display"]?["desc"] is not JsonObject)
        {
            throw new InvalidDataException($"Cannot safely preserve the localisation for '{bit["name"]}'.");
        }

        return bit;
    }

    internal void Expect(EditorState actual, JsonObject? expectedRoot = null, JsonObject? actualRoot = null)
    {
        if (Source.AppId != actual.Source.AppId || !JsonElement.DeepEquals(Source.Limits, actual.Source.Limits) ||
            !JsonNode.DeepEquals(expectedRoot ?? Root, actualRoot ?? actual.Root))
        {
            throw new InvalidDataException("Steamworks records or metadata differ from the expected draft. Stop and review a new export.");
        }
    }
}

internal static class EditorNumbers
{
    internal static int RequiredInt(this JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) &&
        int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number : throw new InvalidDataException($"Missing or invalid Steamworks field '{key}'.");
}
