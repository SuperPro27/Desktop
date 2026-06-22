using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuPlacementTests
{
    [Fact]
    public void Clamp_KeepsMenuInsideRightAndBottomEdges()
    {
        var placement = FenceMenuPlacement.Clamp(
            desiredX: 760,
            desiredY: 560,
            menuWidth: 180,
            menuHeight: 220,
            desktopWidth: 800,
            desktopHeight: 600);

        Assert.Equal(612, placement.X);
        Assert.Equal(372, placement.Y);
    }

    [Fact]
    public void Clamp_DoesNotReturnNegativeCoordinates()
    {
        var placement = FenceMenuPlacement.Clamp(
            desiredX: -20,
            desiredY: -30,
            menuWidth: 180,
            menuHeight: 220,
            desktopWidth: 800,
            desktopHeight: 600);

        Assert.Equal(8, placement.X);
        Assert.Equal(8, placement.Y);
    }
}
