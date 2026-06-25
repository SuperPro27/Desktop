using DesktopBeautifier.Models;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class FenceViewModelTests
{
    [Fact]
    public void AddFence_AppliesThemeDefaultsToNewFence()
    {
        var config = new AppConfig
        {
            Theme = new ThemeConfig
            {
                DefaultIconSize = "large",
                DefaultShowLabels = false
            }
        };
        var viewModel = new MainViewModel(config);

        var fence = viewModel.AddFence();

        Assert.Equal("large", fence.IconSize);
        Assert.False(fence.ShowLabels);
    }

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
    public void Constructor_CreatesTransientVisualState()
    {
        var vm = new FenceViewModel(new FenceConfig());

        vm.VisualState.IsDropTargetHighlighted = true;

        Assert.True(vm.VisualState.IsDropTargetHighlighted);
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

    [Fact]
    public void AddItem_HidesLnkSuffixFromDisplayName()
    {
        var config = new FenceConfig();
        var vm = new FenceViewModel(config);
        var path = Path.Combine(Path.GetTempPath(), "Fork.lnk");

        vm.AddItem(path);

        Assert.Equal("Fork", config.Items[0].DisplayName);
        Assert.Equal("Fork", vm.Items[0].DisplayName);
    }

    [Fact]
    public void AddItem_HidesUrlSuffixFromDisplayName()
    {
        var config = new FenceConfig();
        var vm = new FenceViewModel(config);
        var path = Path.Combine(Path.GetTempPath(), "Age of Wonders 4.url");

        vm.AddItem(path);

        Assert.Equal("Age of Wonders 4", config.Items[0].DisplayName);
        Assert.Equal("Age of Wonders 4", vm.Items[0].DisplayName);
    }

    [Fact]
    public void Constructor_NormalizesPersistedUrlDisplayName()
    {
        var config = new FenceConfig
        {
            Items =
            [
                new FenceItemConfig
                {
                    Path = "C:/Users/name/Desktop/Age of Wonders 4.url",
                    DisplayName = "Age of Wonders 4.url",
                    Kind = "file"
                }
            ]
        };

        var vm = new FenceViewModel(config);

        Assert.Equal("Age of Wonders 4", config.Items[0].DisplayName);
        Assert.Equal("Age of Wonders 4", vm.Items[0].DisplayName);
    }

    [Fact]
    public void RemoveItem_RemovesReferenceButKeepsOriginalFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        File.WriteAllText(path, "image");

        try
        {
            var item = new FenceItemConfig
            {
                Id = "image",
                Path = path,
                DisplayName = "image.png",
                Kind = "file"
            };
            var config = new FenceConfig
            {
                Items = [item]
            };
            var vm = new FenceViewModel(config);

            var removed = vm.RemoveItem("image");

            Assert.True(removed);
            Assert.Empty(config.Items);
            Assert.Empty(vm.Items);
            Assert.True(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MoveItemBefore_ManualMode_ReordersItems()
    {
        var config = new FenceConfig
        {
            SortMode = "manual",
            Items =
            [
                new FenceItemConfig { Id = "a", DisplayName = "a.txt", Path = "C:/a.txt", Kind = "file" },
                new FenceItemConfig { Id = "b", DisplayName = "b.txt", Path = "C:/b.txt", Kind = "file" },
                new FenceItemConfig { Id = "c", DisplayName = "c.txt", Path = "C:/c.txt", Kind = "file" }
            ]
        };
        var vm = new FenceViewModel(config);

        var moved = vm.MoveItemBefore("c", "b");

        Assert.True(moved);
        Assert.Equal(["a", "c", "b"], vm.Items.Select(item => item.Id));
        Assert.Equal(["a", "c", "b"], config.Items.Select(item => item.Id));
    }

    [Fact]
    public void MoveItemBefore_AutomaticSortMode_DoesNotReorderItems()
    {
        var config = new FenceConfig
        {
            SortMode = "name",
            Items =
            [
                new FenceItemConfig { Id = "a", DisplayName = "a.txt", Path = "C:/a.txt", Kind = "file" },
                new FenceItemConfig { Id = "b", DisplayName = "b.txt", Path = "C:/b.txt", Kind = "file" }
            ]
        };
        var vm = new FenceViewModel(config);

        var moved = vm.MoveItemBefore("b", "a");

        Assert.False(moved);
        Assert.Equal(["a", "b"], vm.Items.Select(item => item.Id));
        Assert.Equal(["a", "b"], config.Items.Select(item => item.Id));
    }

    [Fact]
    public void SetIconSize_UpdatesBackingConfigAndIconPixels()
    {
        var config = new FenceConfig();
        var vm = new FenceViewModel(config);

        vm.SetIconSize("large");

        Assert.Equal("large", config.IconSize);
        Assert.Equal(64, vm.IconPixels);
    }

    [Fact]
    public void ToggleShowLabels_UpdatesBackingConfig()
    {
        var config = new FenceConfig { ShowLabels = true };
        var vm = new FenceViewModel(config);

        vm.ToggleShowLabels();

        Assert.False(config.ShowLabels);
        Assert.False(vm.ShowLabels);
    }

    [Fact]
    public void SetSortMode_Name_SortsItemsByDisplayName()
    {
        var config = new FenceConfig
        {
            Items =
            [
                new FenceItemConfig { DisplayName = "b.txt", Path = "C:/b.txt", Kind = "file" },
                new FenceItemConfig { DisplayName = "a.txt", Path = "C:/a.txt", Kind = "file" }
            ]
        };
        var vm = new FenceViewModel(config);

        vm.SetSortMode("name");

        Assert.Equal("name", config.SortMode);
        Assert.Equal("a.txt", vm.Items[0].DisplayName);
        Assert.Equal("a.txt", config.Items[0].DisplayName);
    }
}
