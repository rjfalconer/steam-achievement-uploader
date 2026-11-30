using AchievementUploader.Services;

namespace ImageProcessor;

internal static class Program
{
    private static int Main()
    {
        string[] candidates =
        [
            "data",
            Path.Combine("..", "data"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "data"),
        ];
        var directory = candidates.FirstOrDefault(Directory.Exists);
        if (directory is null)
        {
            Console.Error.WriteLine("Run from the repository root or the ImageProcessor project directory.");
            return 1;
        }

        ImageProcessorService.ProcessAchievementImages(directory);
        return 0;
    }
}
