using DesktopBeautifier.Models;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class IconSelectionTests
{
    [Fact]
    public void SelectItem_SelectsOnlyRequestedItem()
    {
        var first = new FenceItemConfig { Id = "first", Path = "C:/first.lnk", DisplayName = "first" };
        var second = new FenceItemConfig { Id = "second", Path = "C:/second.lnk", DisplayName = "second" };
        var config = new AppConfig();
        var vm = new MainViewModel(config, [first, second]);

        vm.SelectItem(first);
        vm.SelectItem(second);

        Assert.False(first.IsSelected);
        Assert.True(second.IsSelected);
    }

    [Fact]
    public void ClearSelection_ClearsDesktopAndFenceItems()
    {
        var desktopItem = new FenceItemConfig { Id = "desktop", Path = "C:/desktop.lnk", DisplayName = "desktop" };
        var fenceItem = new FenceItemConfig { Id = "fence", Path = "C:/fence.lnk", DisplayName = "fence" };
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Items = [fenceItem]
                }
            ]
        };
        var vm = new MainViewModel(config, [desktopItem]);
        desktopItem.IsSelected = true;
        fenceItem.IsSelected = true;

        vm.ClearSelection();

        Assert.False(desktopItem.IsSelected);
        Assert.False(fenceItem.IsSelected);
    }

    [Fact]
    public void FenceItemConfig_IsSelected_NotifiesChanges()
    {
        var item = new FenceItemConfig();
        var changed = false;
        item.PropertyChanged += (_, args) => changed = args.PropertyName == nameof(FenceItemConfig.IsSelected);

        item.IsSelected = true;

        Assert.True(changed);
    }
}
