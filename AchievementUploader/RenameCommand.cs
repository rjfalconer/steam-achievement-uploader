using System.CommandLine;
using AchievementUploader.Services;

namespace AchievementUploader;

internal static class RenameCommand
{
    internal static Command Create()
    {
        var app = new Option<uint>("--app-id") { Required = true, Description = "Target Steam AppID" };
        var backup = new Option<FileInfo>("--backup") { Required = true, Description = "Editor schema saved with sync --backup before renaming" };
        var map = new Option<FileInfo>("--map") { Required = true, Description = "JSON object mapping existing achievement API names to new names" };
        var apply = Review.Apply();
        var useLogin = LoginCommand.UseLogin();
        var command = new Command("rename", "Rename achievements on their existing Steamworks records. Defaults to a dry run.")
        {
            app, backup, map, apply, useLogin
        };
        command.SetAction(async (result, token) =>
        {
            try
            {
                var id = result.GetRequiredValue(app);
                var archive = await DraftFiles.ReadAsync<EditorSchema>(result.GetRequiredValue(backup), token);
                if (archive.AppId != id || id == 0)
                {
                    throw new InvalidDataException($"The backup does not match AppID {id}.");
                }

                var names = await DraftFiles.ReadAsync<Dictionary<string, string>>(result.GetRequiredValue(map), token);
                using var client = new SteamApiClient(PortalSession.Resolve(id, result.GetValue(useLogin)));
                await RunAsync(client, archive, names, result.GetValue(apply), token);
                return 0;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return 130;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Rename stopped. {ex.Message}");
                return 1;
            }
        });
        return command;
    }

    internal static async Task RunAsync(SteamApiClient client, EditorSchema backup,
        IReadOnlyDictionary<string, string> names, string? reviewed, CancellationToken token)
    {
        if (backup.AppId != client.AppId) throw new InvalidDataException("The backup belongs to another AppID.");
        var live = await client.ReadEditorAsync(token);
        var plan = new RenamePlan(backup, live, names);
        Console.WriteLine($"AppID {client.AppId} | {plan.Pending.Count} renames | {plan.Completed} already complete");
        foreach (var change in plan.Pending)
        {
            Console.WriteLine($"  {change.From} -> {change.To} (stat {change.Slot.StatId}, bit {change.Slot.BitId})");
        }

        if (Review.Approved(reviewed, plan.Fingerprint, plan.Pending.Count > 0))
        {
            await new DraftWriter(client, live).RenameAsync(plan, token);
            Review.Verified(client.AppId);
        }
    }
}
