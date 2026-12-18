using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader;

internal static class SyncCommand
{
    internal static Command Create()
    {
        var app = new Option<uint>("--app-id") { Required = true, Description = "Target Steam AppID" };
        var input = new Option<DirectoryInfo>("--input") { Description = "App-specific definition CSV folder" };
        var useLogin = LoginCommand.UseLogin();
        var current = new Option<FileInfo?>("--current") { Description = "Use a local draft snapshot for an offline dry run" };
        var save = new Option<FileInfo?>("--snapshot") { Description = "Save the draft definitions to a new JSON file during an online dry run" };
        var backup = new Option<FileInfo?>("--backup") { Description = "Save the full editor schema for verifying in-place renames" };
        var apply = Review.Apply();
        var update = new Option<bool>("--update") { Description = "Include changes to existing achievements and their icons" };
        var command = new Command("sync", "Review additions and optional achievement updates. Defaults to a dry run.")
        {
            app, input, current, save, backup, apply, useLogin, update
        };
        var source = new AchievementInput(command);
        command.SetAction(async (result, token) =>
        {
            try
            {
                var appId = result.GetRequiredValue(app);
                var expected = result.GetValue(apply);
                var snapshot = result.GetValue(current);
                var output = result.GetValue(save);
                var archive = result.GetValue(backup);
                if (snapshot is not null && result.GetValue(useLogin))
                {
                    throw new ArgumentException("--use-login requires an online comparison.");
                }

                if ((output is not null || archive is not null) && (snapshot is not null || expected is not null))
                {
                    throw new ArgumentException("--snapshot and --backup require an online dry run.");
                }

                if (snapshot is not null && expected is not null)
                {
                    throw new ArgumentException("An offline comparison cannot write to Steamworks.");
                }

                var folder = result.GetValue(input);
                if ((folder is null) == (result.GetValue(source.Csv) is null))
                    throw new ArgumentException("Provide either --input or --csv.");

                var rows = await source.ReadAsync(result, appId, token);
                var definitions = folder is null ? null : DefinitionPackage.Read(appId, folder.FullName, token);
                using var client = snapshot is null
                    ? new SteamApiClient(PortalSession.Resolve(appId, result.GetValue(useLogin))) : null;
                var editor = client is null ? null : await client.ReadEditorAsync(token);
                var draft = editor?.Draft ?? await DraftFiles.ReadAsync<SteamworksDraft>(snapshot!, token);
                if (draft.AppId != appId) throw new InvalidDataException($"The draft does not match AppID {appId}.");

                var package = definitions ?? DefinitionPackage.FromCsv(draft, rows!, result.GetValue(source.Permission));
                var icons = result.GetValue(source.Images) is { } images
                    ? IconUpload.Read(package, images.FullName, token) : [];
                if (archive is not null) await DraftFiles.WriteAsync(archive, editor!.Source, token);
                if (output is not null) await DraftFiles.WriteAsync(output, draft, token);

                var plan = editor is null
                    ? new DefinitionPlan(package, draft, result.GetValue(update), icons)
                    : new DefinitionPlan(package, editor, result.GetValue(update), icons);
                return await RunAsync(plan, client, expected, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return 130;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Sync stopped. {ex.Message}");
                return 1;
            }
        });
        return command;
    }

    internal static async Task<int> RunAsync(DefinitionPlan plan, SteamApiClient? client, string? expected, CancellationToken token)
    {
        var draft = plan.Current;
        Console.WriteLine($"AppID {draft.AppId} | {(client is null ? "local snapshot" : "Steamworks draft")} | " +
            $"{draft.Achievements.Length}/{draft.MaxAchievements} achievements used");
        foreach (var stat in plan.NewStats)
        {
            var maximum = stat.Max?.ToString(CultureInfo.InvariantCulture) ?? "unset";
            Console.WriteLine($"+ INT {stat.ApiName} ({stat.DisplayName}) | {stat.Permission} | " +
                $"min {stat.Min}, max {maximum}, default {stat.Default}, increment only {stat.IncrementOnly}");
        }

        foreach (var achievement in plan.NewAchievements)
        {
            var set = achievement.SetId == "" ? "base game" : $"set {achievement.SetId}";
            var progress = achievement.ProgressStat == "" ? "" :
                $" | {achievement.ProgressStat} {achievement.ProgressMin}–{achievement.ProgressMax}";
            Console.WriteLine($"+ Achievement {achievement.ApiName} | {achievement.Permission} | {set}{progress}" +
                $"{(achievement.Spoiler ? " | spoiler" : "")}{(achievement.Archived ? " | archived" : "")}");
            Console.WriteLine($"  {achievement.DisplayName} — {achievement.Description}");
        }

        foreach (var change in plan.Updates)
        {
            var (before, after) = change;
            Console.WriteLine($"~ {before.ApiName}");
            void Show<T>(string field, T oldValue, T newValue)
            {
                if (!Equals(oldValue, newValue))
                    Console.WriteLine($"  {field} {JsonSerializer.Serialize(oldValue)} -> {JsonSerializer.Serialize(newValue)}");
            }

            Show("English name", before.DisplayName, after.DisplayName);
            Show("English description", before.Description, after.Description);
            Show("Permission", before.Permission.ToString(), after.Permission.ToString());
            Show("Hidden", before.Spoiler, after.Spoiler);
            Show("Archived", before.Archived, after.Archived);
            Show("Set ID", before.SetId, after.SetId);
            Show("Progress stat", before.ProgressStat, after.ProgressStat);
            Show("Minimum", before.ProgressMin, after.ProgressMin);
            Show("Maximum", before.ProgressMax, after.ProgressMax);
        }

        foreach (var icon in plan.Icons)
        {
            var state = icon.Locked ? "locked" : "achieved";
            Console.WriteLine($"~ Upload {icon.FileName} for {icon.ApiName} ({state}) SHA256 {icon.Sha256}");
        }

        if (plan.Updates.Count + plan.Icons.Length > 0)
            Console.WriteLine($"Update {plan.Updates.Count} achievements and upload {plan.Icons.Length} icons.");

        Console.WriteLine($"Add {plan.NewStats.Length} stats and {plan.NewAchievements.Length} achievements. " +
            $"{plan.Unchanged} unchanged, {plan.Preserved} omitted and preserved, and {plan.Conflicts.Count} conflicts.");
        if (plan.Conflicts.Count != 0)
        {
            foreach (var conflict in plan.Conflicts)
            {
                Console.Error.WriteLine(conflict);
            }

            return 1;
        }

        if (Review.Approved(expected, plan.Fingerprint, plan.HasChanges, client is not null && plan.Editor is not null))
        {
            await new DraftWriter(client!, plan.Editor!).ApplyAsync(plan, token);
            Review.Verified(draft.AppId);
        }

        return 0;
    }
}
