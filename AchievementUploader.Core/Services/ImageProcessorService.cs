namespace AchievementUploader.Services;

public static class ImageProcessorService
{
    public static int ProcessAchievementImages(string imagesDirectory, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(imagesDirectory))
        {
            Console.Error.WriteLine($"Images directory not found: {imagesDirectory}");
            return 0;
        }

        var images = Directory.EnumerateFiles(imagesDirectory, "*.jpg")
            .Where(path => string.Equals(Path.GetExtension(path), ".jpg", StringComparison.OrdinalIgnoreCase))
            .Where(path => !AchievementIconNames.IsUnachieved(Path.GetFileName(path)))
            .ToArray();
        var processed = 0;
        foreach (var image in images)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destination = Path.Combine(imagesDirectory,
                AchievementIconNames.UnachievedJpeg(Path.GetFileNameWithoutExtension(image)));
            if (File.Exists(destination))
            {
                continue;
            }

            try
            {
                AchievementIcons.GenerateUnachieved(image, destination);
                Console.WriteLine($"Created {Path.GetFileName(destination)}.");
                processed++;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Could not process {Path.GetFileName(image)}. {ex.Message}");
            }
        }

        Console.WriteLine($"Generated {processed} unachieved icons.");
        return processed;
    }
}
