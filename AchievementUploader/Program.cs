using System.CommandLine;

namespace AchievementUploader;

internal static class Program
{
    [STAThread]
    // Keep the Windows sign-in action on the STA thread.
    private static int Main(string[] args)
    {
        // Never pass retired credential arguments to the parser's diagnostics.
        if (args.Any(arg => arg.Split(['=', ':'], 2)[0] is "--session-id" or "--steam-login-secure"))
        {
            Console.Error.WriteLine("Session options have been removed. Use login or the SAU session environment variables with sync.");
            return 1;
        }

        if (args.Length > 0 && args[0].StartsWith('-') && args.Any(arg => arg.StartsWith("--csv", StringComparison.Ordinal)))
        {
            Console.Error.WriteLine("Direct upload has been removed. Use sync --csv for a dry run. Include --update to review edits.");
            return 1;
        }

        return Create().Parse(args).Invoke();
    }

    internal static RootCommand Create() => new("Review and sync Steamworks drafts or prepare a browser import.")
    {
        SyncCommand.Create(),
        RenameCommand.Create(),
        PrepareCommand.Create(),
        LoginCommand.Create(),
        LoginCommand.CreateLogout()
    };
}
