using System.CommandLine;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader;

internal static class PrepareCommand
{
    public static Command Create()
    {
        var csv = new Option<FileInfo>("--csv") { Description = "Achievement CSV to import", Required = true };
        var appId = new Option<uint>("--app-id") { Description = "Steam app ID", Required = true };
        var output = new Option<DirectoryInfo>("--output") { Description = "New folder for the Steamworks import files", Required = true };
        var images = new Option<DirectoryInfo?>("--images") { Description = "Optional folder containing achievement icons" };
        var generate = new Option<bool>("--generate-images") { Description = "Generate missing unachieved icons in the export" };
        var permission = new Option<SteamAchievementPermission>("--permission") { Description = "Who can unlock the exported achievements" };

        var command = new Command("prepare", "Prepare an import for the Steamworks achievements editor");
        foreach (var option in new Option[] { csv, appId, output, images, generate, permission })
        {
            command.Options.Add(option);
        }

        command.SetAction(async (result, cancellationToken) =>
        {
            try
            {
                var source = result.GetRequiredValue(csv);
                var destination = result.GetRequiredValue(output);
                var app = result.GetRequiredValue(appId);
                var iconFolder = result.GetValue(images);
                if (iconFolder is { Exists: false })
                {
                    throw new DirectoryNotFoundException($"Images directory not found: {iconFolder.FullName}");
                }

                if (result.GetValue(generate) && iconFolder is null)
                {
                    throw new ArgumentException("--generate-images requires --images.");
                }

                var achievements = await CsvParser.ParseAchievementsAsync(source.FullName, cancellationToken);
                foreach (var achievement in achievements)
                {
                    achievement.Permission = result.GetValue(permission);
                    if (iconFolder is not null)
                    {
                        SteamworksBulkExport.AssignIcons(achievement, iconFolder.FullName);
                    }
                }

                SteamworksBulkExport.Write(app, achievements, destination.FullName, result.GetValue(generate),
                    cancellationToken: cancellationToken);
                Console.WriteLine($"Prepared {achievements.Count} achievements in {destination.FullName}.");
                Console.WriteLine("Review and upload the files in Steamworks under Bulk Import/Export.");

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
