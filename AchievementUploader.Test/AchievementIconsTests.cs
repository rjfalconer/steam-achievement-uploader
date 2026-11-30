using AchievementUploader.Services;
using ImageMagick;

namespace AchievementUploader.Test;

public class AchievementIconsTests
{
    [Test]
    public void GeneratesGreyscaleWithoutOverwritingExistingOutput()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var source = Path.Combine(directory.FullName, "earned.png");
            var output = Path.Combine(directory.FullName, "unearned.png");
            using (var image = new MagickImage(MagickColors.Red, 64, 64))
            {
                image.Write(source);
            }

            AchievementIcons.GenerateUnachieved(source, output);
            using var generated = new MagickImage(output);
            using var pixels = generated.GetPixels();
            var colour = pixels.GetPixel(0, 0).ToColor();
            Assert.That(colour, Is.Not.Null);
            Assert.That(colour!.R, Is.EqualTo(colour.G).And.EqualTo(colour.B));
            Assert.Throws<IOException>(() => AchievementIcons.GenerateUnachieved(source, output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
