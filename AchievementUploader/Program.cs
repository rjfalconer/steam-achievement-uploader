using System.CommandLine;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader;

internal class Program
{
    private static async Task<int> Main(string[] args)
    {
        var csvFileOption = new Option<string>("--csv")
        {
            Description = "Path to the CSV file containing achievement data",
            Required = true
        };

        var imagesDirectoryOption = new Option<string?>("--images")
        {
            Description = "Path to the directory containing achievement images",
        };

        var sessionIdOption = new Option<string>("--session-id")
        {
            Description = "Steam session ID",
            Required = true
        };

        var steamLoginSecureOption = new Option<string>("--steam-login-secure")
        {
            Description = "Steam login secure cookie value",
            Required = true
        };

        var appIdOption = new Option<string>("--app-id")
        {
            Description = "Steam App ID",
            Required = true
        };

        var generateImagesOption = new Option<bool>("--generate-images")
        {
            Description = "Generate greyscale _unachieved versions of achievement images before uploading",
        };

        var permissionOption = new Option<int>("--permission")
        {
            Description = "Permission level for achievements (0 = Client, 1 = GameServer, 2 = Official Game Server)",
            DefaultValueFactory = _ => 0
        };

        var rootCommand = new RootCommand("Steam Achievement Uploader - Automate the process of defining Steam achievements")
        {
            csvFileOption,
            imagesDirectoryOption,
            sessionIdOption,
            steamLoginSecureOption,
            appIdOption,
            generateImagesOption,
            permissionOption
        };

        rootCommand.SetAction((p, cancellationToken) => ProcessAchievements(
            p.GetRequiredValue(csvFileOption),
            p.GetValue(imagesDirectoryOption),
            p.GetRequiredValue(sessionIdOption),
            p.GetRequiredValue(steamLoginSecureOption),
            p.GetRequiredValue(appIdOption),
            p.GetValue(generateImagesOption),
            p.GetValue(permissionOption),
            cancellationToken)
        );

        rootCommand.Subcommands.Add(PrepareCommand.Create());
        return await rootCommand.Parse(args).InvokeAsync();
    }

    private static async Task<int> ProcessAchievements(
        string csv, string? images, string sessionId, string steamLoginSecure, string appId, bool generateImages,
        int permission, CancellationToken cancellationToken)
    {
        try
        {
            Console.WriteLine("Steam Achievement Uploader");
            Console.WriteLine("==========================");
            Console.WriteLine();

            if (!File.Exists(csv))
            {
                Console.Error.WriteLine($"CSV file not found: {Path.GetFullPath(csv)}");
                return 1;
            }

            if (generateImages && !Directory.Exists(images))
            {
                Console.Error.WriteLine("Provide an existing directory with --images.");
                return 1;
            }

            if (permission is < 0 or > 2)
            {
                Console.Error.WriteLine("--permission must be 0 (client), 1 (game server), or 2 (official game server).");
                return 1;
            }

            Console.Write("Parsing CSV file... ");
            var achievements = await CsvParser.ParseAchievementsAsync(csv, cancellationToken);
            Console.WriteLine($"found {achievements.Count} achievements");

            // Generate greyscale images if requested
            if (generateImages)
            {
                Console.WriteLine();
                ImageProcessorService.ProcessAchievementImages(images!, cancellationToken);
                Console.WriteLine();
            }

            var session = new SteamSession
            {
                SessionId = sessionId,
                SteamLoginSecure = steamLoginSecure,
                AppId = appId
            };

            using var steamClient = new SteamApiClient(session);
            var uploadService = new AchievementUploadService(steamClient, images, permission);

            return await uploadService.ProcessAchievementsAsync(achievements, cancellationToken) ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }
}
