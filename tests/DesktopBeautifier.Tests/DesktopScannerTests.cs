using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopScannerTests
{
    [Fact]
    public void Scan_ReturnsFilesAndDirectoriesWithoutMovingThem()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "a.txt"), "hello");
        File.WriteAllText(Path.Combine(directory, "Steam.lnk"), "shortcut");
        Directory.CreateDirectory(Path.Combine(directory, "folder"));
        var scanner = new DesktopScanner([directory]);

        var items = scanner.Scan().ToList();

        Assert.Contains(items, item => item.DisplayName == "a.txt" && item.Kind == "file");
        Assert.Contains(items, item => item.DisplayName == "Steam" && item.Kind == "file");
        Assert.Contains(items, item => item.DisplayName == "folder" && item.Kind == "folder");
        Assert.True(File.Exists(Path.Combine(directory, "a.txt")));
    }
}
