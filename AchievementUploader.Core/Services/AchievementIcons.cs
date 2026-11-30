using ImageMagick;

namespace AchievementUploader.Services;

public static class AchievementIcons
{
    public static void GenerateUnachieved(string source, string destination)
    {
        using var image = new MagickImage(source);
        image.Modulate(new Percentage(100), new Percentage(0), new Percentage(100));
        WriteIcon(image, destination);
    }

    public static void WriteSteamworksPng(string source, string destination)
    {
        using var image = new MagickImage(source);
        image.AutoOrient();
        image.Resize(256, 256);
        image.Extent(256, 256, Gravity.Center, MagickColors.Transparent);
        WriteIcon(image, destination);
    }

    private static void WriteIcon(MagickImage image, string destination)
    {
        var temporaryPath = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(destination))!,
            AchievementIconNames.StagingFileName(Path.GetExtension(destination)));
        try
        {
            image.Write(temporaryPath);
            File.Move(temporaryPath, destination);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
