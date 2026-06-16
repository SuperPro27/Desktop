using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopSyncServiceTests
{
    [Fact]
    public void SyncIntoDefaultFence_AddsMissingDesktopItems()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "default",
                    Items = []
                }
            ]
        };
        var desktopItems = new[]
        {
            new FenceItemConfig
            {
                Id = "desktop-item",
                Path = "C:/Users/name/Desktop/Fork.lnk",
                DisplayName = "Fork",
                Kind = "file"
            }
        };

        var added = DesktopSyncService.SyncIntoDefaultFence(config, desktopItems);

        Assert.Equal(1, added);
        Assert.Single(config.Fences[0].Items);
        Assert.Equal("Fork", config.Fences[0].Items[0].DisplayName);
    }

    [Fact]
    public void SyncIntoDefaultFence_DoesNotDuplicateExistingPaths()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "default",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "existing",
                            Path = "C:/Users/name/Desktop/Fork.lnk",
                            DisplayName = "Fork",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var desktopItems = new[]
        {
            new FenceItemConfig
            {
                Id = "desktop-item",
                Path = "C:/Users/name/Desktop/Fork.lnk",
                DisplayName = "Fork",
                Kind = "file"
            }
        };

        var added = DesktopSyncService.SyncIntoDefaultFence(config, desktopItems);

        Assert.Equal(0, added);
        Assert.Single(config.Fences[0].Items);
    }
}
