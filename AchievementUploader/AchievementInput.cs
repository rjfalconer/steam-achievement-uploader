using System.CommandLine;
using AchievementUploader.Models;
using AchievementUploader.Services;

namespace AchievementUploader;

// The same authoring format and icon discovery apply to browser imports and live sync.
internal sealed class AchievementInput(Command command)
{
    internal Option<FileInfo?> Csv { get; } = Add<FileInfo?>(command, "--csv", "Single-file achievement CSV");
    internal Option<DirectoryInfo?> Images { get; } = Add<DirectoryInfo?>(command, "--images", "Folder containing JPEG or PNG achievement icons");
    internal Option<SteamAchievementPermission?> Permission { get; } = Add<SteamAchievementPermission?>(command, "--permission", "Unlock permission for --csv");

    private static Option<T> Add<T>(Command command, string name, string description)
    {
        var option = new Option<T>(name) { Description = description };
        command.Options.Add(option);
        return option;
    }

    internal async Task<List<Achievement>?> ReadAsync(ParseResult result, uint appId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfZero(appId);
        if (result.GetValue(Images) is { Exists: false } directory)
            throw new DirectoryNotFoundException($"Images directory not found: {directory.FullName}");

        var permission = result.GetValue(Permission);
        if (result.GetValue(Csv) is not { } csv)
        {
            if (permission.HasValue) throw new ArgumentException("--permission applies only to --csv.");
            return null;
        }

        if (permission.HasValue && !Enum.IsDefined(permission.Value))
            throw new ArgumentException("Unknown --permission for --csv.");

        DefinitionRules.CheckAppFile(appId, csv.FullName);
        var rows = await CsvParser.ParseAchievementsAsync(csv.FullName, token);
        foreach (var row in rows) row.Permission = permission ?? SteamAchievementPermission.Client;
        return rows;
    }
}
