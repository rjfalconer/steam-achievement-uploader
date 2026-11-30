using AchievementUploader.Models;

namespace AchievementUploader.Services;

public class AchievementUploadService(SteamApiClient steamClient, string? imagesFolder, int permission = 0)
{
    public async Task<bool> ProcessAchievementsAsync(
        List<Achievement> achievements, CancellationToken cancellationToken = default)
    {
        ValidateInput(achievements);
        if (achievements.Count == 0)
        {
            Console.Error.WriteLine("The CSV contains no achievements.");
            return false;
        }

        var existing = await steamClient.FetchAchievementsAsync(cancellationToken);
        Console.WriteLine($"Processing {achievements.Count} over {existing.Count} existing achievements.");
        var failures = 0;

        foreach (var achievement in achievements)
        {
            Console.WriteLine($"Processing {achievement.Id} - {achievement.DisplayName}");
            try
            {
                var (statId, bitId) = existing.TryGetValue(achievement.Id, out var saved)
                    ? (saved.StatId, saved.BitId ?? 0)
                    : await CreateAsync(cancellationToken);

                if (!await steamClient.SaveAchievementAsync(achievement, statId, bitId, permission, cancellationToken))
                {
                    Console.Error.WriteLine($"Steamworks did not save {achievement.Id}.");
                    failures++;
                }
                else if (imagesFolder is not null &&
                    !await UploadImagesAsync(achievement, imagesFolder, statId, bitId, cancellationToken))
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

    private async Task<(int StatId, int BitId)> CreateAsync(CancellationToken cancellationToken)
    {
        var created = await steamClient.CreateNewAchievementAsync(cancellationToken);
        return (created.StatId, created.BitId);
    }

    private async Task<bool> UploadImagesAsync(
        Achievement achievement, string folder, int statId, int bitId, CancellationToken cancellationToken)
    {
        achievement.IconPath = Path.Combine(folder, $"{achievement.Id}.jpg");
        achievement.UnachievedIconPath = Path.Combine(folder, $"{achievement.Id}_unachieved.jpg");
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

    private void ValidateInput(List<Achievement> achievements)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var achievement in achievements)
        {
            if (string.IsNullOrWhiteSpace(achievement.Id) || !ids.Add(achievement.Id))
            {
                throw new InvalidDataException("Each achievement must have a nonempty, unique API name.");
            }

            if (imagesFolder is not null && !AchievementIconNames.IsValid(achievement.Id))
            {
                throw new InvalidDataException($"The API name '{achievement.Id}' cannot be used as an icon filename.");
            }
        }
    }
}
