using System.CommandLine;
using System.ComponentModel;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader;

internal static class PrepareCommand
{
    public static Command Create()
    {
        var definitions = new Option<FileInfo?>("--definitions") { Description = "Steamworks achievement definitions CSV" };
        var localisation = new Option<FileInfo?>("--localisation") { Description = "Steamworks achievement localisation CSV" };
        var setLocalisation = new Option<FileInfo?>("--set-localisation") { Description = "Steamworks set localisation CSV" };
        var csv = new Option<FileInfo?>("--csv") { Description = "Single-file achievement CSV to convert to Steamworks CSV files" };
        var appId = new Option<uint>("--app-id") { Description = "Steam app ID", Required = true };
        var output = new Option<DirectoryInfo>("--output") { Description = "New folder for the Steamworks import files", Required = true };
        var images = new Option<DirectoryInfo?>("--images") { Description = "Optional folder containing achievement icons" };
        var permission = new Option<SteamAchievementPermission>("--permission") { Description = "Who can unlock achievements from --csv" };
        var open = new Option<bool>("--open-steamworks") { Description = "Open Steamworks in your default browser for sign-in and import" };

        var command = new Command("prepare", "Prepare an import for the Steamworks achievements editor");
        foreach (var option in new Option[] { definitions, localisation, setLocalisation, csv, appId, output, images, permission, open })
        {
            command.Options.Add(option);
        }

        command.SetAction(async (result, cancellationToken) =>
        {
            try
            {
                var source = result.GetValue(csv);
                var nativeDefinitions = result.GetValue(definitions);
                var nativeLocalisation = result.GetValue(localisation);
                var nativeSetLocalisation = result.GetValue(setLocalisation);
                var destination = result.GetRequiredValue(output);
                var app = result.GetRequiredValue(appId);
                var iconFolder = result.GetValue(images);

                if ((source is null) == (nativeDefinitions is null))
                {
                    throw new ArgumentException("Provide either --definitions or --csv.");
                }

                if (nativeDefinitions is null && (nativeLocalisation is not null || nativeSetLocalisation is not null))
                {
                    throw new ArgumentException("--localisation and --set-localisation require --definitions.");
                }

                if (nativeDefinitions is not null && result.GetResult(permission) is { Implicit: false })
                {
                    throw new ArgumentException("--permission applies only to --csv. Set permissions in the definitions CSV.");
                }

                if (iconFolder is { Exists: false })
                {
                    throw new DirectoryNotFoundException($"Images directory not found: {iconFolder.FullName}");
                }

                int count;
                if (nativeDefinitions is not null)
                {
                    count = SteamworksBulkExport.WriteNative(app, nativeDefinitions.FullName, destination.FullName,
                        nativeLocalisation?.FullName, nativeSetLocalisation?.FullName, iconFolder?.FullName, cancellationToken);
                }
                else
                {
                    var achievements = await CsvParser.ParseAchievementsAsync(source!.FullName, cancellationToken);
                    foreach (var achievement in achievements)
                    {
                        achievement.Permission = result.GetValue(permission);
                    }

                    if (iconFolder is not null)
                    {
                        SteamworksBulkExport.AssignIcons(achievements, iconFolder.FullName, cancellationToken);
                    }

                    SteamworksBulkExport.Write(app, achievements, destination.FullName, cancellationToken);
                    count = achievements.Count;
                }

                Console.WriteLine($"Prepared {count} achievements in {destination.FullName}.");
                Console.WriteLine("Review and upload the files in Steamworks under Bulk Import/Export.");
                Console.WriteLine(SteamworksPortal.AchievementsEditor(app));
                if (result.GetValue(open))
                {
                    try
                    {
                        SteamworksPortal.OpenAchievementsEditor(app);
                    }
                    catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
                    {
                        Console.Error.WriteLine($"Could not open Steamworks in your browser. Open the URL above. {ex.Message}");
                    }
                }

                return 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return 130;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Could not prepare the import. {ex.Message}");
                return 1;
            }
        });
        return command;
    }
}
