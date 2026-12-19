using System.CommandLine;
using AchievementUploader.Services;

namespace AchievementUploader;

internal static class LoginCommand
{
    internal static Option<bool> UseLogin() => new("--use-login")
    {
        Description = "Use the Steamworks session saved by login for this AppID on Windows"
    };

    internal static Command Create() => CreateCommand("login", "Sign in to Steamworks in a dedicated Windows browser window");
    internal static Command CreateLogout() => CreateCommand("logout", "Forget the locally saved session for this AppID");

    private static Command CreateCommand(string name, string description)
    {
        var app = new Option<uint>("--app-id") { Required = true, Description = "Target Steam AppID" };
        var command = new Command(name, description) { app };
        command.SetAction(result =>
        {
#if WINDOWS
            var appId = result.GetRequiredValue(app);
            ArgumentOutOfRangeException.ThrowIfZero(appId);
            var store = new WindowsSessionStore();
            if (name == "logout")
            {
                store.Forget(appId);
                Console.WriteLine($"Forgot the local session for AppID {appId}. Steamworks sessions elsewhere are unaffected.");
                return 0;
            }

            Console.WriteLine($"Sign in to Steamworks for AppID {appId} in the SAU window. Close it to cancel.");
            ApplicationConfiguration.Initialize();
            using var window = new SteamworksSignIn(appId, store);
            var resultCode = window.ShowDialog();
            if (resultCode == DialogResult.Abort) return 1;
            if (resultCode != DialogResult.OK)
            {
                Console.Error.WriteLine("Sign-in cancelled. No session saved.");
                return 1;
            }

            Console.WriteLine($"Verified AppID {appId}. Use --use-login with this AppID to reuse the saved session.");
            return 0;
#else
            Console.Error.WriteLine("Browser sign-in requires Windows and the Microsoft Edge WebView2 Runtime.");
            return 1;
#endif
        });
        return command;
    }
}
