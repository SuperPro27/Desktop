using DesktopBeautifier.Models;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class FenceViewModelTests
{
    [Fact]
    public void ToggleCollapsed_UpdatesBackingConfig()
    {
        var config = new FenceConfig { Collapsed = false };
        var vm = new FenceViewModel(config);

        vm.ToggleCollapsed();

        Assert.True(config.Collapsed);
        Assert.True(vm.Collapsed);
    }

    [Fact]
    public void AddItem_DoesNotDuplicateSamePath()
    {
        var config = new FenceConfig();
        var vm = new FenceViewModel(config);
        var path = Path.Combine(Path.GetTempPath(), "same.txt");

        vm.AddItem(path);
        vm.AddItem(path);

        Assert.Single(config.Items);
    }
}
