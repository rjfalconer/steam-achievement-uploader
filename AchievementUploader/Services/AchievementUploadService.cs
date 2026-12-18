using AchievementUploader.Models;

namespace AchievementUploader.Services;

public class AchievementUploadService(SteamApiClient steamClient, string? imagesFolder, int permission = 0)
{
    public async Task<bool> ProcessAchievementsAsync(
        List<Achievement> achievements, CancellationToken cancellationToken = default)
    {
        if (achievements.Count == 0)
        {
            Console.Error.WriteLine("The CSV contains no achievements.");
            return false;
        }

        var validAchievements = SelectValidAchievements(achievements);
        if (validAchievements.Count == 0)
        {
            return false;
        }

        var existing = await steamClient.FetchAchievementsAsync(cancellationToken);
        Console.WriteLine($"Processing {validAchievements.Count} over {existing.Count} existing achievements.");
        var failures = achievements.Count - validAchievements.Count;

        foreach (var achievement in validAchievements)
        {
            Console.WriteLine($"Processing {achievement.Id} - {achievement.DisplayName}");
            try
            {
                if (!existing.TryGetValue(achievement.Id, out var saved))
                {
                    var created = await steamClient.CreateNewAchievementAsync(cancellationToken);
                    saved = new AchievementDetails { ApiName = achievement.Id, StatId = created.StatId, BitId = created.BitId };
                    existing.Add(achievement.Id, saved);
                }

                var bitId = saved.BitId ?? 0;
                if (!await steamClient.SaveAchievementAsync(achievement, saved.StatId, bitId, permission, cancellationToken))
                {
                    Console.Error.WriteLine($"Steamworks did not save {achievement.Id}.");
                    failures++;
                }
                else if (imagesFolder is not null &&
                    !await UploadImagesAsync(achievement, imagesFolder, saved.StatId, bitId, cancellationToken))
                {
                    failures++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                Console.Error.WriteLine($"Could not process {achievement.Id}. {ex.Message}");
                failures++;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        Console.WriteLine($"Completed {achievements.Count - failures} of {achievements.Count} achievements.");
        return failures == 0;
    }

    private async Task<bool> UploadImagesAsync(
        Achievement achievement, string folder, int statId, int bitId, CancellationToken cancellationToken)
    {
        achievement.IconPath = Path.Combine(folder, $"{achievement.Id}.jpg");
        achievement.UnachievedIconPath = Path.Combine(folder, AchievementIconNames.UnachievedJpeg(achievement.Id));
        var complete = true;
        foreach (var (path, unachieved) in new[] { (achievement.IconPath, false), (achievement.UnachievedIconPath, true) })
        {
            if (!File.Exists(path))
            {
                Console.Error.WriteLine($"Achievement icon not found: {path}");
                continue;
            }

            var result = await steamClient.UploadImageAsync(path, statId, bitId, unachieved, cancellationToken);
            if (!result.Success)
            {
                Console.Error.WriteLine($"Could not upload {Path.GetFileName(path)}. {result.Error}");
                complete = false;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        return complete;
    }

    private List<Achievement> SelectValidAchievements(List<Achievement> achievements)
    {
        var validAchievements = new List<Achievement>();
        foreach (var achievement in achievements)
        {
            if (string.IsNullOrWhiteSpace(achievement.Id))
            {
                Console.Error.WriteLine("Skipped an achievement with an empty API name.");
                continue;
            }

            if (imagesFolder is not null && !AchievementIconNames.IsValid(achievement.Id))
            {
                Console.Error.WriteLine($"Skipped '{achievement.Id}' because its API name cannot be used as an icon filename.");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(achievement.SteamSetId))
            {
                throw new InvalidDataException("Use the prepare command to assign achievements to Steamworks sets.");
            }

            validAchievements.Add(achievement);
        }

        return validAchievements;
    }
}
