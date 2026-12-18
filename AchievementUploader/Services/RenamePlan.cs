using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

internal sealed record EditorSchema(uint AppId, JsonElement Schema, JsonElement Limits)
{
    internal SteamworksDraft Definitions() => SteamworksDraftReader.Read(AppId, Schema, Limits);

    internal JsonObject ComparableSchema()
    {
        var result = JsonSerializer.SerializeToNode(Schema)!.AsObject();
        result.Remove("version");
        // Steam encodes dense bit IDs as a zero-based array and sparse IDs as object keys.
        if (result["stats"] is JsonObject stats)
        {
            foreach (var (_, stat) in stats)
            {
                if ((string?)stat?["type"] != "ACHIEVEMENTS" || stat!["bits"] is not JsonArray bits) continue;
                var indexed = new JsonObject();
                for (var i = 0; i < bits.Count; i++)
                {
                    indexed.Add(i.ToString(CultureInfo.InvariantCulture), bits[i]?.DeepClone());
                }

                stat["bits"] = indexed;
            }
        }

        return result;
    }
}

internal sealed record AchievementSlot(string StatId, string BitId)
{
    internal JsonObject Find(JsonObject schema) =>
        (schema["stats"]?[StatId]?["bits"]?[BitId] as JsonObject)
        ?? throw new InvalidDataException($"Missing achievement record {StatId}/{BitId}.");
}

internal sealed record Rename(AchievementSlot Slot, string From, string To)
{
    internal void Update(JsonObject bit)
    {
        bit["name"] = To;
        // The editor derives these two localisation keys from the API name.
        // Preserve every language value and any independently named token.
        foreach (var (field, suffix) in new[] { ("name", "_NAME"), ("desc", "_DESC") })
        {
            var text = bit["display"]![field]!;
            if ((string?)text["token"] == From + suffix)
            {
                text["token"] = To + suffix;
            }
        }
    }
}

internal sealed class RenamePlan
{
    internal List<Rename> Pending { get; } = [];
    internal string Fingerprint { get; }
    internal int Completed { get; }

    internal RenamePlan(EditorSchema backup, EditorSchema live, IReadOnlyDictionary<string, string> map)
    {
        if (backup.AppId == 0 || backup.AppId != live.AppId || map.Count == 0)
        {
            throw new InvalidDataException("The backup must match the live AppID and the rename map must contain at least one entry.");
        }

        var draft = backup.Definitions();
        var baseline = backup.ComparableSchema();
        var current = live.ComparableSchema();
        var slots = Index(baseline);
        var occupied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in draft.Stats.Select(s => s.ApiName).Concat(slots.Keys))
        {
            if (!occupied.Add(name))
            {
                throw new InvalidDataException($"Ambiguous name '{name}' in the backup.");
            }
        }

        foreach (var (from, to) in map)
        {
            if (!slots.TryGetValue(from, out var slot))
            {
                throw new InvalidDataException($"No achievement named '{from}' in the backup.");
            }

            if (string.IsNullOrEmpty(to) || to.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') || !occupied.Add(to))
            {
                throw new InvalidDataException($"Invalid or conflicting API name for '{from}'. Choose a new name using letters, digits, or underscores.");
            }

            var bit = slot.Find(baseline);
            if (bit["display"]?["name"] is not JsonObject || bit["display"]?["desc"] is not JsonObject ||
                bit["progress"] is JsonObject progress && (string?)progress["value"]?["operation"] != "statvalue")
            {
                throw new InvalidDataException($"Cannot safely preserve the editor fields for '{from}'.");
            }

            var change = new Rename(slot, from, to);
            if ((string?)slot.Find(current)["name"] == to)
            {
                // Only the very same record may count as a completed rename on retry.
                change.Update(bit);
                Completed++;
            }
            else
            {
                Pending.Add(change);
            }
        }

        CheckState(baseline, current, backup, live);
        Fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { backup, live, map })));
    }

    internal static void CheckState(JsonObject expected, JsonObject actual, EditorSchema before, EditorSchema after)
    {
        if (before.AppId != after.AppId || !JsonElement.DeepEquals(before.Limits, after.Limits) ||
            !JsonNode.DeepEquals(expected, actual))
        {
            throw new InvalidDataException("Steamworks records or metadata differ from the expected draft. Stop and review a new export.");
        }
    }

    private static Dictionary<string, AchievementSlot> Index(JsonObject schema)
    {
        var slots = new Dictionary<string, AchievementSlot>(StringComparer.Ordinal);
        if (schema["stats"] is not JsonObject stats)
        {
            throw new InvalidDataException("Renaming requires explicit Steamworks stat IDs.");
        }

        foreach (var (statId, stat) in stats)
        {
            if ((string?)stat?["type"] != "ACHIEVEMENTS") continue;
            if (!ValidId(statId, 1) || stat!["bits"] is not JsonObject bits)
            {
                throw new InvalidDataException("Renaming requires explicit Steamworks achievement IDs.");
            }

            foreach (var (bitId, bit) in bits)
            {
                var name = (string?)bit?["name"];
                if (!ValidId(bitId, 0) || int.Parse(bitId, CultureInfo.InvariantCulture) > 31 ||
                    string.IsNullOrWhiteSpace(name) || !slots.TryAdd(name, new(statId, bitId)))
                {
                    throw new InvalidDataException("Ambiguous Steamworks achievement record.");
                }
            }
        }

        return slots;
    }

    private static bool ValidId(string value, int min) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) &&
        id >= min && id.ToString(CultureInfo.InvariantCulture) == value;
}
