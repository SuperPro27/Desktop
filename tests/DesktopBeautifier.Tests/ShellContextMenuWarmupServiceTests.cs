using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellContextMenuWarmupServiceTests
{
    [Fact]
    public void SelectWarmupPath_PrefersExistingDesktopItem()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "warmup.txt");
        File.WriteAllText(path, "warmup");

        try
        {
            var selected = ShellContextMenuWarmupService.SelectWarmupPath(
                [new FenceItemConfig { Path = path }],
                []);

            Assert.Equal(path, selected);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SelectWarmupPath_FallsBackToExistingFenceItem()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "fence.txt");
        File.WriteAllText(path, "warmup");

        try
        {
            var selected = ShellContextMenuWarmupService.SelectWarmupPath(
                [],
                [
                    new FenceConfig
                    {
                        Items = [new FenceItemConfig { Path = path }]
                    }
                ]);

            Assert.Equal(path, selected);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SelectWarmupPath_ReturnsNullWhenNoPathExists()
    {
        var selected = ShellContextMenuWarmupService.SelectWarmupPath(
            [new FenceItemConfig { Path = "C:/missing.txt" }],
            [
                new FenceConfig
                {
                    Items = [new FenceItemConfig { Path = "C:/also-missing.txt" }]
                }
            ]);

        Assert.Null(selected);
    }
}
