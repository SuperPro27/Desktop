using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ScreenPlacementServiceTests
{
    [Fact]
    public void CenterInPrimary_WhenPrimaryIsMiddleScreen_UsesPrimaryCanvasBounds()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1),
            new MonitorWorkArea("right", false, 1920, 0, 1280, 984, 1)
        ]);

        var placement = ScreenPlacementService.CenterInPrimary(320, 180, layout);

        Assert.Equal(2080, placement.X);
        Assert.Equal(426, placement.Y);
    }

    [Fact]
    public void CenterInPrimary_WhenNegativeMonitorExists_DoesNotUseVirtualDesktopCenter()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1920, 0, 1920, 1040, 1),
            new MonitorWorkArea("primary", true, 0, 0, 2560, 1400, 1)
        ]);

        var placement = ScreenPlacementService.CenterInPrimary(400, 300, layout);

        Assert.Equal(3000, placement.X);
        Assert.Equal(550, placement.Y);
    }

    [Fact]
    public void ClampPopupToMonitor_WhenPointIsOnSecondaryScreen_StaysInsideThatScreen()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1),
            new MonitorWorkArea("right", false, 1920, 0, 1280, 984, 1)
        ]);

        var placement = ScreenPlacementService.ClampPopupToMonitor(3150, 950, 180, 120, layout);

        Assert.Equal(3012, placement.X);
        Assert.Equal(856, placement.Y);
    }

    [Fact]
    public void GetSubMenuPlacement_WhenRightSideWouldCrossScreen_FlipsLeftInsideSameMonitor()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 500, 400, 1),
            new MonitorWorkArea("right", false, 500, 0, 500, 400, 1)
        ]);

        var placement = ScreenPlacementService.GetSubMenuPlacement(
            mainMenuX: 340,
            mainMenuY: 40,
            mainMenuWidth: 180,
            subMenuWidth: 150,
            subMenuHeight: 120,
            topOffset: 34,
            layout);

        Assert.Equal(190, placement.X);
        Assert.Equal(74, placement.Y);
    }
}
