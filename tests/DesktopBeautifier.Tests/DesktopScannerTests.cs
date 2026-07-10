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

    [Fact]
    public async Task ScanAsync_ReturnsItemsAndChecksKnownPathsOffTheCallerFlow()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var existing = Path.Combine(directory, "existing.txt");
        File.WriteAllText(existing, "hello");
        var missing = Path.Combine(directory, "missing.txt");
        var scanner = new DesktopScanner([directory]);

        try
        {
            var result = await scanner.ScanAsync([existing, missing]);

            Assert.Contains(result.Items, item => item.Path == existing);
            Assert.Contains(existing, result.ExistingKnownPaths);
            Assert.DoesNotContain(missing, result.ExistingKnownPaths);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
