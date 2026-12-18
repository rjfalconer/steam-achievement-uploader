using System.Text.Json.Nodes;

namespace AchievementUploader.Services;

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
        : this(backup, new EditorState(live), map) { }

    internal RenamePlan(EditorSchema backup, EditorState current, IReadOnlyDictionary<string, string> map)
    {
        var live = current.Source;
        if (backup.AppId == 0 || backup.AppId != live.AppId || map.Count == 0)
        {
            throw new InvalidDataException("The backup must match the live AppID and the rename map must contain at least one entry.");
        }

        var baseline = new EditorState(backup);
        var occupied = baseline.Draft.Stats.Select(s => s.ApiName).Concat(baseline.Slots.Keys)
            .ToHashSet(DefinitionRules.NameComparer);
        foreach (var (from, to) in map)
        {
            if (!baseline.Slots.TryGetValue(from, out var slot))
            {
                throw new InvalidDataException($"No achievement named '{from}' in the backup.");
            }

            if (string.IsNullOrEmpty(to) || to.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') || !occupied.Add(to))
            {
                throw new InvalidDataException($"Invalid or conflicting API name for '{from}'. Choose a new name using letters, digits, or underscores.");
            }

            var bit = baseline.EditableBit(slot);
            var change = new Rename(slot, from, to);
            if ((string?)slot.Find(current.Root)["name"] == to)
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

        baseline.Expect(current);
        Fingerprint = ReviewHash.Of(new { backup, live, map });
    }
}
