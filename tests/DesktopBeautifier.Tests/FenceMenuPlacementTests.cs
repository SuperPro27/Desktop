using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuPlacementTests
{
    [Fact]
    public void Clamp_KeepsMenuInsideRightAndBottomEdges()
    {
        var placement = FenceMenuPlacement.Clamp(
            requestedX: 760,
            requestedY: 560,
            menuWidth: 180,
            menuHeight: 184,
            surfaceWidth: 800,
            surfaceHeight: 600);

        Assert.Equal(612, placement.X);
        Assert.Equal(408, placement.Y);
    }

    [Fact]
    public void Clamp_DoesNotReturnNegativePosition()
    {
        var placement = FenceMenuPlacement.Clamp(
            requestedX: -20,
            requestedY: -30,
            menuWidth: 180,
            menuHeight: 184,
            surfaceWidth: 800,
            surfaceHeight: 600);

        Assert.Equal(8, placement.X);
        Assert.Equal(8, placement.Y);
    }

    [Fact]
    public void Clamp_WhenMonitorBoundsProvided_KeepsMenuInsideThatMonitor()
    {
        var placement = FenceMenuPlacement.Clamp(
            requestedX: 3150,
            requestedY: 950,
            menuWidth: 180,
            menuHeight: 120,
            monitorBounds: new FenceBounds(1920, 0, 1280, 984));

        Assert.Equal(3012, placement.X);
        Assert.Equal(856, placement.Y);
    }
}
