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
    public void SetIconSize_GridKeepsNativeIconPixelsAndUpdatesBackingConfig()
    {
        var config = new FenceConfig();
        var vm = new FenceViewModel(config);

        vm.SetIconSize("large");

        Assert.Equal("large", config.IconSize);
        Assert.Equal(48, vm.IconPixels);
    }

    [Theory]
    [InlineData("grid", 86, 48, 100)]
    [InlineData("compact", 86, 48, 100)]
    [InlineData("cover-card", 132, 72, 122)]
    [InlineData("wide-card", 188, 64, 86)]
    public void SetViewMode_UpdatesMediumItemMetrics(string viewMode, double itemWidth, int iconPixels, double itemMinHeight)
    {
        var config = new FenceConfig();
        var vm = new FenceViewModel(config);

        vm.SetViewMode(viewMode);

        Assert.Equal(viewMode, config.ViewMode);
        Assert.Equal(viewMode, vm.ViewMode);
        Assert.Equal(itemWidth, vm.ItemWidth);
        Assert.Equal(iconPixels, vm.IconPixels);
        Assert.Equal(itemMinHeight, vm.ItemMinHeight);
    }

    [Theory]
    [InlineData("cover-card", "small", 112, 64, 108)]
    [InlineData("cover-card", "large", 156, 88, 142)]
    [InlineData("wide-card", "small", 164, 48, 74)]
    [InlineData("wide-card", "large", 220, 80, 102)]
    public void CardViewModes_RespectIconSize(string viewMode, string iconSize, double itemWidth, int iconPixels, double itemMinHeight)
    {
        var config = new FenceConfig();
        var vm = new FenceViewModel(config);

        vm.SetViewMode(viewMode);
        vm.SetIconSize(iconSize);

        Assert.Equal(itemWidth, vm.ItemWidth);
        Assert.Equal(iconPixels, vm.IconPixels);
        Assert.Equal(itemMinHeight, vm.ItemMinHeight);
    }

    [Fact]
    public void SetNativeDesktopMetrics_UpdatesGridAndCompactButNotCardSizes()
    {
        var vm = new FenceViewModel(new FenceConfig());

        vm.SetNativeDesktopMetrics(40, 74, 88);

        Assert.Equal(40, vm.IconPixels);
        Assert.Equal(74, vm.ItemWidth);
        Assert.Equal(88, vm.ItemMinHeight);
        vm.SetViewMode("compact");
        Assert.Equal(40, vm.IconPixels);
        Assert.Equal(74, vm.ItemWidth);
        vm.SetViewMode("cover-card");
        Assert.Equal(72, vm.IconPixels);
        Assert.Equal(132, vm.ItemWidth);
    }

    [Fact]
    public void SetViewMode_IgnoresUnsupportedMode()
    {
        var config = new FenceConfig { ViewMode = "grid" };
        var vm = new FenceViewModel(config);

        vm.SetViewMode("animated");

        Assert.Equal("grid", config.ViewMode);
        Assert.Equal("grid", vm.ViewMode);
    }

    [Fact]
    public void SetItemCover_SupportedExistingImage_UpdatesItemCover()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, [1, 2, 3]);
        var config = new FenceConfig
        {
            Items =
            [
                new FenceItemConfig { Id = "item", Path = "C:/app.lnk", DisplayName = "App", Kind = "file" }
            ]
        };
        var vm = new FenceViewModel(config);

        try
        {
            var changed = vm.SetItemCover("item", path);

            Assert.True(changed);
            Assert.Equal(path, config.Items[0].CoverImagePath);
            Assert.Equal(path, vm.Items[0].CoverImagePath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("C:/missing.png")]
    [InlineData("C:/cover.txt")]
    public void SetItemCover_InvalidPath_DoesNotChangeItem(string coverPath)
    {
        var item = new FenceItemConfig
        {
            Id = "item",
            Path = "C:/app.lnk",
            DisplayName = "App",
            Kind = "file",
            CoverImagePath = "C:/old.png"
        };
        var config = new FenceConfig { Items = [item] };
        var vm = new FenceViewModel(config);

        var changed = vm.SetItemCover("item", coverPath);

        Assert.False(changed);
        Assert.Equal("C:/old.png", item.CoverImagePath);
    }

    [Fact]
    public void ClearItemCover_RemovesCoverAndNotifiesItem()
    {
        var item = new FenceItemConfig
        {
            Id = "item",
            Path = "C:/app.lnk",
            DisplayName = "App",
            Kind = "file",
            CoverImagePath = "C:/old.png"
        };
        var config = new FenceConfig { Items = [item] };
        var vm = new FenceViewModel(config);
        var notifications = new List<string?>();
        vm.Items[0].PropertyChanged += (_, e) => notifications.Add(e.PropertyName);

        var changed = vm.ClearItemCover("item");

        Assert.True(changed);
        Assert.Null(config.Items[0].CoverImagePath);
        Assert.Contains(nameof(FenceItemConfig.CoverImagePath), notifications);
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
