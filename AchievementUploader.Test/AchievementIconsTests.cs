using AchievementUploader.Services;
using ImageMagick;

namespace AchievementUploader.Test;

public class AchievementIconsTests
{
    [Test]
    public void BatchIgnoresFilesAlreadyMarkedUnachieved()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var source = Path.Combine(directory.FullName, "earned.jpg");
            using (var image = new MagickImage(MagickColors.Red, 64, 64))
            {
                image.Write(source);
            }

            File.Copy(source, Path.Combine(directory.FullName, "earned_unachieved_backup.jpg"));

            Assert.That(ImageProcessorService.ProcessAchievementImages(directory.FullName), Is.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(directory.FullName, "earned_unachieved.jpg")), Is.True);
            Assert.That(File.Exists(Path.Combine(directory.FullName, "earned_unachieved_backup_unachieved.jpg")), Is.False);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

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
