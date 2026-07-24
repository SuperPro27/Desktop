using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class DesktopAutoArrangeTests
{
    [Fact]
    public void Enable_ArrangesLooseItemsTopToBottomUsingNativeGrid()
    {
        var (config, viewModel) = CreateViewModel(autoArrange: false);
        viewModel.ApplyDesktopLayout(CreateLayout());
        var revision = config.NativeDesktopLayout.VirtualLayoutRevision;

        Assert.True(viewModel.SetAutoArrangeLooseDesktopIcons(true));

        Assert.True(viewModel.AutoArrangeLooseDesktopIcons);
        Assert.Equal(28, viewModel.DesktopItems[0].X);
        Assert.Equal(28, viewModel.DesktopItems[0].Y);
        Assert.Equal(28, viewModel.DesktopItems[1].X);
        Assert.Equal(140, viewModel.DesktopItems[1].Y);
        Assert.Equal(revision + 1, config.NativeDesktopLayout.VirtualLayoutRevision);
    }

    [Fact]
    public void Disable_AllowsLooseItemToKeepFreeDragPosition()
    {
        var (_, viewModel) = CreateViewModel(autoArrange: true);
        viewModel.ApplyDesktopLayout(CreateLayout());
        viewModel.ArrangeLooseDesktopItems();
        Assert.True(viewModel.SetAutoArrangeLooseDesktopIcons(false));

        Assert.True(viewModel.MoveDesktopItem(
            viewModel.DesktopItems[0].Id,
            new FenceBounds(300, 240, 86, 100)));

        Assert.False(viewModel.AutoArrangeLooseDesktopIcons);
        Assert.Equal(300, viewModel.DesktopItems[0].CanvasX);
        Assert.Equal(240, viewModel.DesktopItems[0].CanvasY);
    }

    [Fact]
    public void Drag_WhenEnabled_ReordersItemsAndKeepsPackedGrid()
    {
        var (_, viewModel) = CreateViewModel(autoArrange: true);
        viewModel.ApplyDesktopLayout(CreateLayout());
        viewModel.ArrangeLooseDesktopItems();
        var second = viewModel.DesktopItems[1];

        Assert.True(viewModel.MoveDesktopItem(
            second.Id,
            new FenceBounds(28, 28, 86, 100)));

        Assert.Same(second, viewModel.DesktopItems[0]);
        Assert.Equal(28, second.X);
        Assert.Equal(28, second.Y);
        Assert.Equal(28, viewModel.DesktopItems[1].X);
        Assert.Equal(140, viewModel.DesktopItems[1].Y);
    }

    [Fact]
    public void Remove_WhenEnabled_ClosesTheVacatedGridCell()
    {
        var (_, viewModel) = CreateViewModel(autoArrange: true);
        viewModel.ApplyDesktopLayout(CreateLayout());
        viewModel.ArrangeLooseDesktopItems();
        var secondPath = viewModel.DesktopItems[1].Path;

        Assert.True(viewModel.RemoveDesktopItemByPath(viewModel.DesktopItems[0].Path));

        var remaining = Assert.Single(viewModel.DesktopItems);
        Assert.Equal(secondPath, remaining.Path);
        Assert.Equal(28, remaining.X);
        Assert.Equal(28, remaining.Y);
    }

    [Fact]
    public void Arrange_WithItemsOnTwoMonitors_KeepsEachItemOnItsSourceMonitor()
    {
        var (config, viewModel) = CreateViewModel(autoArrange: true);
        config.DesktopItemLayouts[0].MonitorId = "left";
        config.DesktopItemLayouts[1].MonitorId = "main";
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1920, 0, 1920, 1040, 1),
            new MonitorWorkArea("main", true, 0, 0, 1920, 1040, 1)
        ]);
        viewModel.ApplyDesktopLayout(layout);

        viewModel.ArrangeLooseDesktopItems();

        Assert.Equal("left", config.DesktopItemLayouts[0].MonitorId);
        Assert.Equal("main", config.DesktopItemLayouts[1].MonitorId);
        Assert.Equal(28, config.DesktopItemLayouts[0].X);
        Assert.Equal(28, config.DesktopItemLayouts[1].X);
        Assert.Equal(28, config.DesktopItemLayouts[0].Y);
        Assert.Equal(28, config.DesktopItemLayouts[1].Y);
    }

    [Fact]
    public void DragAcrossMonitors_WhenEnabled_ChangesOnlyDraggedItemMonitor()
    {
        var (config, viewModel) = CreateViewModel(autoArrange: true);
        config.DesktopItemLayouts[0].MonitorId = "left";
        config.DesktopItemLayouts[1].MonitorId = "main";
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1920, 0, 1920, 1040, 1),
            new MonitorWorkArea("main", true, 0, 0, 1920, 1040, 1)
        ]);
        viewModel.ApplyDesktopLayout(layout);
        viewModel.ArrangeLooseDesktopItems();

        Assert.True(viewModel.MoveDesktopItem(
            viewModel.DesktopItems[0].Id,
            new FenceBounds(1950, 28, 86, 100)));

        Assert.All(config.DesktopItemLayouts, item => Assert.Equal("main", item.MonitorId));
    }

    private static (AppConfig Config, MainViewModel ViewModel) CreateViewModel(bool autoArrange)
    {
        var firstPath = @"C:\Users\name\Desktop\First.lnk";
        var secondPath = @"C:\Users\name\Desktop\Second.lnk";
        var config = AppConfig.CreateDefault();
        config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons = autoArrange;
        config.DesktopItemLayouts.AddRange(
        [
            new DesktopItemLayoutConfig
            {
                Path = firstPath,
                ShellIdentity = ShellItemIdentity.FromFileSystemPath(firstPath),
                MonitorId = "primary",
                X = 500,
                Y = 400,
                Width = 86,
                Height = 100
            },
            new DesktopItemLayoutConfig
            {
                Path = secondPath,
                ShellIdentity = ShellItemIdentity.FromFileSystemPath(secondPath),
                MonitorId = "primary",
                X = 700,
                Y = 500,
                Width = 86,
                Height = 100
            }
        ]);
        var viewModel = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Id = "first",
                    Path = firstPath,
                    ShellIdentity = ShellItemIdentity.FromFileSystemPath(firstPath)
                },
                new FenceItemConfig
                {
                    Id = "second",
                    Path = secondPath,
                    ShellIdentity = ShellItemIdentity.FromFileSystemPath(secondPath)
                }
            ]);
        return (config, viewModel);
    }

    private static DesktopLayout CreateLayout()
    {
        return MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1040, 1)
        ]);
    }
}
