using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader;

internal static class SyncCommand
{
    private static readonly JsonSerializerOptions SnapshotOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter<SteamAchievementPermission>(allowIntegerValues: false) },
    };

    internal static Command Create()
    {
        var app = new Option<uint>("--app-id") { Required = true, Description = "Target Steam AppID" };
        var input = new Option<DirectoryInfo>("--input") { Required = true, Description = "App-specific definition CSV folder" };
        var useLogin = LoginCommand.UseLogin();
        var current = new Option<FileInfo?>("--current") { Description = "Use a local draft snapshot for an offline dry run" };
        var save = new Option<FileInfo?>("--snapshot") { Description = "Save the draft definitions to a new JSON file during an online dry run" };
        var backup = new Option<FileInfo?>("--backup") { Description = "Save the full editor schema for verifying in-place renames" };
        var apply = new Option<string?>("--apply") { Description = "Add missing definitions to the draft using the reviewed plan hash" };
        var command = new Command("sync", "Compare INT stats and achievements with a Steamworks draft. Defaults to a dry run.")
        {
            app, input, current, save, backup, apply, useLogin
        };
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

                var package = DefinitionPackage.Read(appId, result.GetRequiredValue(input).FullName, token);
                if (snapshot is not null)
                {
                    var draft = JsonSerializer.Deserialize<SteamworksDraft>(
                        await File.ReadAllBytesAsync(snapshot.FullName, token), SnapshotOptions)
                        ?? throw new InvalidDataException("Invalid draft snapshot.");
                    return await RunAsync(package, draft, null, null, token);
                }

                using var client = new SteamApiClient(result.GetValue(useLogin)
                    ? PortalSession.Load(appId)
                    : PortalSession.FromEnvironment(appId));
                var editor = await client.ReadEditorSchemaAsync(token);
                var remote = editor.Definitions();
                if (archive is not null)
                {
                    await using var file = archive.Open(FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await JsonSerializer.SerializeAsync(file, editor, SnapshotOptions, token);
                }

                if (output is not null)
                {
                    await using var file = output.Open(FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await JsonSerializer.SerializeAsync(file, remote, SnapshotOptions, token);
                }

                return await RunAsync(package, remote, client, expected, token);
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

    internal static async Task<int> RunAsync(DefinitionPackage package, SteamworksDraft draft,
        SteamApiClient? client, string? expected, CancellationToken token)
    {
        var plan = new DefinitionPlan(package, draft);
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

        if (expected is null)
        {
            Console.WriteLine("Dry run. No writes.");
            if (client is not null && plan.NewStats.Length + plan.NewAchievements.Length > 0)
            {
                Console.WriteLine($"To save these additions to the draft, repeat with --apply {plan.Fingerprint}");
            }

            return 0;
        }

        if (client is null || expected != plan.Fingerprint)
        {
            throw new InvalidOperationException("The plan does not match. Review a fresh online dry run.");
        }

        await client.AddDefinitionsAsync(plan, token);
        Console.WriteLine($"Verified the draft for AppID {draft.AppId}. No changes published.");
        return 0;
    }
}
