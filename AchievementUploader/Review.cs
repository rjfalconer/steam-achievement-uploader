using System.CommandLine;

namespace AchievementUploader;

internal static class Review
{
    internal static Option<string?> Apply() => new("--apply")
    {
        Description = "Save the exact live plan approved by its dry-run hash"
    };

    internal static bool Approved(string? supplied, string fingerprint, bool changes, bool online = true)
    {
        if (supplied is null)
        {
            Console.WriteLine("Dry run. No writes.");
            if (changes && online) Console.WriteLine($"To save this draft, repeat with --apply {fingerprint}");
            return false;
        }

        if (!online || !changes || supplied != fingerprint)
            throw new InvalidOperationException("No matching live plan. Review a fresh online dry run.");

        return true;
    }

    internal static void Verified(uint appId) =>
        Console.WriteLine($"Verified the draft for AppID {appId}. No changes published.");
}
