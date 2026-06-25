using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopItemRenameServiceTests
{
    [Fact]
    public void BuildTargetPath_PreservesShortcutExtensionWhenHiddenInUi()
    {
        var path = DesktopItemRenameService.BuildTargetPath(
            "C:/Users/name/Desktop/Fork.lnk",
            "Fork Beta");

        Assert.Equal("C:/Users/name/Desktop/Fork Beta.lnk", path.Replace('\\', '/'));
    }

    [Fact]
    public void BuildTargetPath_UsesRequestedNameForNormalFiles()
    {
        var path = DesktopItemRenameService.BuildTargetPath(
            "C:/Users/name/Desktop/readme.txt",
            "notes.md");

        Assert.Equal("C:/Users/name/Desktop/notes.md", path.Replace('\\', '/'));
    }

    [Fact]
    public void TryRename_RejectsExistingTarget()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.url");
        var target = Path.Combine(directory, "target.url");
        File.WriteAllText(source, "[InternetShortcut]");
        File.WriteAllText(target, "[InternetShortcut]");

        try
        {
            var result = DesktopItemRenameService.TryRename(source, "target");

            Assert.False(result.Succeeded);
            Assert.Equal(source, result.NewPath);
            Assert.True(File.Exists(source));
            Assert.True(File.Exists(target));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
