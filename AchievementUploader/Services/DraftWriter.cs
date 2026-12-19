using System.Text.Json.Nodes;

namespace AchievementUploader.Services;

// Keep the last verified state. Re-read immediately before a write, even after
// pacing requests, so an intervening edit stops the batch.
internal sealed class DraftWriter(SteamApiClient client, EditorState baseline)
{
    private EditorState _expected = baseline;

    private async Task<EditorState> RefreshAsync(CancellationToken token)
    {
        if (_expected.Source.AppId != client.AppId)
            throw new InvalidOperationException("Cannot write to another AppID.");

        var fresh = await client.ReadEditorAsync(token);
        _expected.Expect(fresh);
        return fresh;
    }

    internal async Task ApplyAsync(DefinitionPlan plan, CancellationToken token)
    {
        if (plan.Desired.AppId != client.AppId || plan.Conflicts.Count != 0)
            throw new InvalidOperationException("Cannot apply a conflicting plan or target another app.");

        if (plan.NewStats.Length > 0)
        {
            var cursor = await client.ReadMaxStatIdAsync(token);
            foreach (var stat in plan.NewStats)
            {
                var before = await RefreshAsync(token);
                if (cursor < before.HighestId)
                    throw new InvalidDataException("The Steamworks allocation cursor is behind an occupied stat ID.");

                var allocated = await client.AllocateStatAsync(cursor, token);
                before.VerifyStat(await client.ReadEditorAsync(token), allocated.Id, null);
                await client.SaveStatAsync(stat, allocated.Id, token);
                _expected = await client.ReadEditorAsync(token);
                before.VerifyStat(_expected, allocated.Id, stat);
                cursor = allocated.Cursor;
            }
        }

        foreach (var row in plan.NewAchievements)
        {
            var before = await RefreshAsync(token);
            var slot = await client.SaveAchievementAsync(row, null, null, token);
            if (before.Slots.ContainsValue(slot) || before.Stats.ContainsKey(slot.StatId))
                throw new InvalidDataException("Steamworks returned an occupied achievement slot. Check the draft before retrying.");

            _expected = await client.ReadEditorAsync(token);
            before.VerifyAddition(_expected, slot, row);
        }

        foreach (var change in plan.Updates)
        {
            var before = await RefreshAsync(token);
            var slot = before.Slots[change.Before.ApiName];
            var bit = before.EditableBit(slot).DeepClone().AsObject();
            change.SetEnglish(bit);
            await client.SaveAchievementAsync(change.After, slot, bit, token);
            _expected = await client.ReadEditorAsync(token);
            before.VerifyUpdate(_expected, slot, change);
        }

        foreach (var icon in plan.Icons)
        {
            var before = await RefreshAsync(token);
            var slot = before.Slots[icon.ApiName];
            await client.UploadIconAsync(icon, slot, token);
            _expected = await client.ReadEditorAsync(token);
            before.VerifyIcon(_expected, slot, icon);
        }
    }

    internal async Task RenameAsync(RenamePlan plan, CancellationToken token)
    {
        foreach (var change in plan.Pending)
        {
            if (change != plan.Pending[0]) await Task.Delay(TimeSpan.FromSeconds(1), token);
            var before = await RefreshAsync(token);
            var expected = before.Root.DeepClone().AsObject();
            var bit = change.Slot.Find(expected);
            change.Update(bit);
            var row = before.Draft.Achievements.Single(a => a.ApiName == change.From) with { ApiName = change.To };
            await client.SaveAchievementAsync(row, change.Slot, bit, token);
            _expected = await client.ReadEditorAsync(token);
            before.Expect(_expected, expected);
        }
    }
}
