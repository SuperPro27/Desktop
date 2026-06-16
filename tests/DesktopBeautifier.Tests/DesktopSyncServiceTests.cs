using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopSyncServiceTests
{
    [Fact]
    public void CreateVirtualDesktopItems_ReturnsDesktopItemsOutsideFences()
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

        var virtualItems = DesktopSyncService.CreateVirtualDesktopItems(config, desktopItems).ToList();

        Assert.Single(virtualItems);
        Assert.Empty(config.Fences[0].Items);
        Assert.Equal("Fork", virtualItems[0].DisplayName);
    }

    [Fact]
    public void CreateVirtualDesktopItems_ExcludesItemsAlreadyInAnyFence()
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

        var virtualItems = DesktopSyncService.CreateVirtualDesktopItems(config, desktopItems).ToList();

        Assert.Empty(virtualItems);
        Assert.Single(config.Fences[0].Items);
    }
}
