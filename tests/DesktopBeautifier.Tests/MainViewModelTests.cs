using DesktopBeautifier.Models;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void AddFence_AddsViewModelAndBackingConfig()
    {
        var config = new AppConfig();
        var vm = new MainViewModel(config);

        var fence = vm.AddFence();

        Assert.Single(vm.Fences);
        Assert.Single(config.Fences);
        Assert.Equal(config.Fences[0].Id, fence.Id);
    }

    [Fact]
    public void RemoveFence_RemovesFenceButKeepsOriginalFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(file, "desktop item");

        try
        {
            var config = new AppConfig
            {
                Fences =
                [
                    new FenceConfig
                    {
                        Items =
                        [
                            new FenceItemConfig
                            {
                                Path = file,
                                DisplayName = Path.GetFileName(file),
                                Kind = "file"
                            }
                        ]
                    }
                ]
            };
            var vm = new MainViewModel(config);

            vm.RemoveFence(vm.Fences[0]);

            Assert.Empty(vm.Fences);
            Assert.Empty(config.Fences);
            Assert.True(File.Exists(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void RemoveItem_RemovesItemFromMatchingFence()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "source",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "item",
                            Path = "C:/image.png",
                            DisplayName = "image.png",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);

        var removed = vm.RemoveItem("source", "item");

        Assert.True(removed);
        Assert.Empty(config.Fences[0].Items);
        Assert.Empty(vm.Fences[0].Items);
    }

    [Fact]
    public void RemoveDesktopItemByPath_RemovesVirtualDesktopItem()
    {
        var config = new AppConfig();
        var desktopItem = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var vm = new MainViewModel(config, [desktopItem]);

        var removed = vm.RemoveDesktopItemByPath("C:/Users/name/Desktop/Fork.lnk");

        Assert.True(removed);
        Assert.Empty(vm.DesktopItems);
    }

    [Fact]
    public void MoveItemToDesktop_RemovesFenceItemAndRestoresVirtualDesktopItem()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "source",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "item",
                            Path = "C:/Users/name/Desktop/Madoka.url",
                            DisplayName = "Madoka",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);

        var moved = vm.MoveItemToDesktop("source", "item");

        Assert.True(moved);
        Assert.Empty(config.Fences[0].Items);
        Assert.Empty(vm.Fences[0].Items);
        var desktopItem = Assert.Single(vm.DesktopItems);
        Assert.NotEqual("item", desktopItem.Id);
        Assert.Equal("C:/Users/name/Desktop/Madoka.url", desktopItem.Path);
        Assert.Equal("Madoka", desktopItem.DisplayName);
    }
}
