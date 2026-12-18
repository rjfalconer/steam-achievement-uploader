using ImageMagick;

namespace AchievementUploader.Services;

public static class AchievementIcons
{
    public static void WriteSteamworksPng(string source, string destination)
    {
        using var image = new MagickImage(source);
        image.AutoOrient();
        image.Resize(256, 256);
        image.Extent(256, 256, Gravity.Center, MagickColors.Transparent);

        var temporaryPath = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(destination))!,
            $".{Guid.NewGuid():N}{Path.GetExtension(destination)}");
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
