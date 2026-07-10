using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopCoordinateMapperTests
{
    [Fact]
    public void CreateLayout_AtTwoHundredPercent_UsesRootDipBoundsWithoutDoubleScaling()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 3200, 1904, 2)
        ]);

        Assert.Equal(1600, layout.VirtualBounds.Width);
        Assert.Equal(952, layout.VirtualBounds.Height);
        Assert.Equal(3200, layout.PhysicalVirtualBounds.Width);
        Assert.Equal(2, layout.RootDpiScale);
    }

    [Fact]
    public void LocalDipAndCanvas_RoundTripAcrossMixedScaleMonitor()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1040, 1),
            new MonitorWorkArea("right", false, 1920, 0, 3840, 2080, 2)
        ]);
        var monitor = layout.FindWorkArea("right")!;
        var local = new FenceBounds(100, 80, 360, 240);

        var canvas = DesktopCoordinateMapper.MonitorLocalDipToCanvas(local, monitor, layout);
        var restored = DesktopCoordinateMapper.CanvasToMonitorLocalDip(canvas, monitor, layout);

        Assert.Equal(2120, canvas.X);
        Assert.Equal(160, canvas.Y);
        Assert.Equal(720, canvas.Width);
        Assert.Equal(local, restored);
    }

    [Fact]
    public void ScreenPixelsAndCanvas_RoundTripWithNegativeVirtualOrigin()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -3200, 0, 3200, 1904, 2),
            new MonitorWorkArea("primary", true, 0, 0, 3200, 1904, 2)
        ]);

        var canvas = DesktopCoordinateMapper.ScreenPixelsToCanvas(-1600, 1000, layout);
        var screen = DesktopCoordinateMapper.CanvasToScreenPixels(canvas.X, canvas.Y, layout);

        Assert.Equal(800, canvas.X);
        Assert.Equal(500, canvas.Y);
        Assert.Equal(-1600, screen.X);
        Assert.Equal(1000, screen.Y);
    }
}
