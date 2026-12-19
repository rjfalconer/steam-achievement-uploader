using System.Globalization;
using System.Text.Json.Nodes;
using AchievementUploader.Models;

namespace AchievementUploader.Services;

// Account for the one approved edit, then compare everything else, including
// records omitted from the input, all languages, and the portal's record IDs.
internal static class EditorVerification
{
    internal static void VerifyStat(this EditorState before, EditorState after, int id, StatDefinition? row)
    {
        var key = id.ToString(CultureInfo.InvariantCulture);
        var stats = after.Root["stats"]!.AsObject();
        // Allocation can either reserve an ID or create a placeholder in the draft.
        if (row is null && !stats.ContainsKey(key))
        {
            before.Expect(after);
            return;
        }

        if (before.Root["stats"]![key] is not null || !after.Stats.TryGetValue(key, out var actual) ||
            (row is null ? actual.Type != "INT" || actual.ApiName != $"stat_{key}" : actual != row))
        {
            throw new InvalidDataException($"Unexpected Steamworks stat at ID {id}. Check the draft before retrying.");
        }

        var rest = after.Root.DeepClone().AsObject();
        rest["stats"]!.AsObject().Remove(key);
        before.Expect(after, actualRoot: rest);
    }

    internal static void VerifyAddition(this EditorState before, EditorState after, AchievementSlot slot, AchievementDefinition row)
    {
        if (after.Slots.GetValueOrDefault(row.ApiName) != slot || !after.Draft.Achievements.Contains(row))
        {
            throw new InvalidDataException($"Steamworks did not save '{row.ApiName}' in the expected slot.");
        }

        var rest = after.Root.DeepClone().AsObject();
        var stats = rest["stats"]!.AsObject();
        var bits = stats[slot.StatId]!["bits"]!.AsObject();
        bits.Remove(slot.BitId);
        if (bits.Count == 0 && before.Root["stats"]![slot.StatId] is null) stats.Remove(slot.StatId);
        before.Expect(after, actualRoot: rest);
    }

    internal static void VerifyUpdate(this EditorState before, EditorState after, AchievementSlot slot, AchievementUpdate change)
    {
        var (old, row) = change;
        if (after.Slots.GetValueOrDefault(row.ApiName) != slot || !after.Draft.Achievements.Contains(row))
        {
            throw new InvalidDataException($"Steamworks did not confirm the update to '{row.ApiName}'.");
        }

        var expected = before.Root.DeepClone().AsObject();
        var bit = slot.Find(expected);
        var actual = slot.Find(after.Root);
        // Steam may encode equivalent flags and bounds as strings or numbers. The
        // typed comparison above already checked the values of these changed fields.
        void Accept(string key, bool changed)
        {
            if (!changed) return;
            if (actual.ContainsKey(key)) bit[key] = actual[key]?.DeepClone();
            else bit.Remove(key);
        }

        Accept("permission", old.Permission != row.Permission);
        Accept("groupid", old.SetId != row.SetId);
        Accept("archived", old.Archived != row.Archived);
        Accept("progress", (old.ProgressStat, old.ProgressMin, old.ProgressMax) != (row.ProgressStat, row.ProgressMin, row.ProgressMax));
        if (old.Spoiler != row.Spoiler)
        {
            var display = bit["display"]!.AsObject();
            if (actual["display"]!["hidden"] is { } hidden) display["hidden"] = hidden.DeepClone();
            else display.Remove("hidden");
        }

        change.SetEnglish(bit);
        before.Expect(after, expected);
    }

    internal static void SetEnglish(this AchievementUpdate change, JsonObject bit)
    {
        if (change.Before.DisplayName != change.After.DisplayName)
            bit["display"]!["name"]!["english"] = change.After.DisplayName;
        if (change.Before.Description != change.After.Description)
            bit["display"]!["desc"]!["english"] = change.After.Description;
    }

    internal static void VerifyIcon(this EditorState before, EditorState after, AchievementSlot slot, IconUpload icon)
    {
        var expected = before.Root.DeepClone().AsObject();
        var display = slot.Find(expected)["display"]!;
        var key = icon.Locked ? "icon_gray" : "icon";
        var reference = slot.Find(after.Root)["display"]?[key]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(reference) || display[key]?.ToString() == reference)
        {
            throw new InvalidDataException($"Cannot confirm a changed {key} for '{icon.ApiName}'. Check the artwork in Steamworks.");
        }

        display[key] = reference;
        before.Expect(after, expected);
    }
}
