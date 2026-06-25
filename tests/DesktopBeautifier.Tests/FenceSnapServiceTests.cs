using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceSnapServiceTests
{
    [Fact]
    public void Adjust_ClampsFenceInsideDesktop()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(-40, 760, 360, 160),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(0, bounds.X);
        Assert.Equal(740, bounds.Y);
        Assert.Equal(360, bounds.Width);
        Assert.Equal(160, bounds.Height);
    }

    [Fact]
    public void Adjust_SnapsNearDesktopEdgesWithinTwelvePixels()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(9, 11, 360, 240),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(0, bounds.X);
        Assert.Equal(0, bounds.Y);
    }

    [Fact]
    public void Adjust_SnapsRightAndBottomNearDesktopEdges()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(832, 652, 360, 240),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(840, bounds.X);
        Assert.Equal(660, bounds.Y);
    }

    [Fact]
    public void Adjust_SnapsToSiblingFenceEdgesWithinTenPixels()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(489, 197, 260, 160),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences:
            [
                new FenceBounds(120, 200, 360, 240)
            ]);

        Assert.Equal(480, bounds.X);
        Assert.Equal(200, bounds.Y);
    }

    [Fact]
    public void Adjust_ClampsResizeToMinimumAndDesktopBounds()
    {
        var bounds = FenceSnapService.Adjust(
            new FenceBounds(1040, 820, 80, 40),
            desktopWidth: 1200,
            desktopHeight: 900,
            siblingFences: []);

        Assert.Equal(980, bounds.X);
        Assert.Equal(780, bounds.Y);
        Assert.Equal(220, bounds.Width);
        Assert.Equal(120, bounds.Height);
    }
}
