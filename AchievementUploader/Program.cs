using System.CommandLine;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader;

internal class Program
{
    [STAThread]
    // A synchronous entry point keeps the Windows sign-in action on the STA thread.
    private static int Main(string[] args)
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

        var sessionIdOption = new Option<string?>("--session-id")
        {
            Description = "Steam session ID",
        };

        var steamLoginSecureOption = new Option<string?>("--steam-login-secure")
        {
            Description = "Steam login secure cookie value",
        };

        var useLogin = LoginCommand.UseLogin();
        var appIdOption = new Option<uint>("--app-id")
        {
            Description = "Steam App ID",
            Required = true
        };

        var permissionOption = new Option<int>("--permission")
        {
            Description = "Permission level for achievements (0 = Client, 1 = GameServer, 2 = Official Game Server)",
            DefaultValueFactory = _ => 0
        };

        var rootCommand = new RootCommand("Prepare, compare, and upload Steamworks definitions. Without a subcommand, upload achievements immediately.")
        {
            csvFileOption,
            imagesDirectoryOption,
            sessionIdOption,
            steamLoginSecureOption,
            useLogin,
            appIdOption,
            permissionOption
        };

        rootCommand.SetAction((p, cancellationToken) => ProcessAchievements(
            p.GetRequiredValue(csvFileOption),
            p.GetValue(imagesDirectoryOption),
            p.GetValue(sessionIdOption),
            p.GetValue(steamLoginSecureOption),
            p.GetValue(useLogin),
            p.GetRequiredValue(appIdOption),
            p.GetValue(permissionOption),
            cancellationToken)
        );

        rootCommand.Subcommands.Add(PrepareCommand.Create());
        rootCommand.Subcommands.Add(SyncCommand.Create());
        rootCommand.Subcommands.Add(RenameCommand.Create());
        rootCommand.Subcommands.Add(LoginCommand.Create());
        rootCommand.Subcommands.Add(LoginCommand.CreateLogout());
        return rootCommand.Parse(args).Invoke();
    }

    private static async Task<int> ProcessAchievements(
        string csv, string? images, string? sessionId, string? steamLoginSecure, bool useLogin, uint appId,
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

            if (permission is < 0 or > 2)
            {
                Console.Error.WriteLine("--permission must be 0 (client), 1 (game server), or 2 (official game server).");
                return 1;
            }

            Console.Write("Parsing CSV file... ");
            var achievements = await CsvParser.ParseAchievementsAsync(csv, cancellationToken);
            Console.WriteLine($"found {achievements.Count} achievements");

            var session = PortalSession.ForUpload(appId, useLogin, sessionId, steamLoginSecure);

            using var steamClient = new SteamApiClient(session);
            if (useLogin)
            {
                await steamClient.VerifyAppAsync(cancellationToken);
            }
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
