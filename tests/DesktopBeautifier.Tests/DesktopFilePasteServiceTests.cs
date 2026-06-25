using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopFilePasteServiceTests
{
    [Fact]
    public void BuildAvailablePath_AppendsCopySuffixWhenTargetExists()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "Fork.lnk"), "existing");

        try
        {
            var target = DesktopFilePasteService.BuildAvailablePath(
                Path.Combine(directory, "Fork.lnk"),
                directory);

            Assert.Equal(Path.Combine(directory, "Fork - 副本.lnk"), target);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void PasteFiles_CopiesFileToTargetDirectory()
    {
        var sourceDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var targetDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDirectory);
        Directory.CreateDirectory(targetDirectory);
        var source = Path.Combine(sourceDirectory, "note.txt");
        File.WriteAllText(source, "hello");

        try
        {
            var result = DesktopFilePasteService.PasteFiles([source], targetDirectory, move: false);

            var pasted = Assert.Single(result);
            Assert.Equal(Path.Combine(targetDirectory, "note.txt"), pasted);
            Assert.True(File.Exists(source));
            Assert.Equal("hello", File.ReadAllText(pasted));
        }
        finally
        {
            Directory.Delete(sourceDirectory, recursive: true);
            Directory.Delete(targetDirectory, recursive: true);
        }
    }

    [Fact]
    public void PasteFiles_MovesFileToTargetDirectory()
    {
        var sourceDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var targetDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sourceDirectory);
        Directory.CreateDirectory(targetDirectory);
        var source = Path.Combine(sourceDirectory, "move.txt");
        File.WriteAllText(source, "hello");

        try
        {
            var result = DesktopFilePasteService.PasteFiles([source], targetDirectory, move: true);

            var pasted = Assert.Single(result);
            Assert.Equal(Path.Combine(targetDirectory, "move.txt"), pasted);
            Assert.False(File.Exists(source));
            Assert.Equal("hello", File.ReadAllText(pasted));
        }
        finally
        {
            if (Directory.Exists(sourceDirectory))
            {
                Directory.Delete(sourceDirectory, recursive: true);
            }

            Directory.Delete(targetDirectory, recursive: true);
        }
    }
}
