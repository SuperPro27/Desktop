using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceBoundaryTests
{
    [Fact]
    public void Clamp_SnapsLeftAndTopEdges()
    {
        var bounds = FenceBoundary.Clamp(-30, -20, 300, 200, 1200, 800);

        Assert.Equal(0, bounds.X);
        Assert.Equal(0, bounds.Y);
        Assert.Equal(300, bounds.Width);
        Assert.Equal(200, bounds.Height);
    }

    [Fact]
    public void Clamp_SnapsRightAndBottomEdges()
    {
        var bounds = FenceBoundary.Clamp(1050, 720, 300, 200, 1200, 800);

        Assert.Equal(900, bounds.X);
        Assert.Equal(600, bounds.Y);
    }

    [Fact]
    public void Clamp_KeepsVisibleFenceUnchanged()
    {
        var bounds = FenceBoundary.Clamp(120, 80, 360, 240, 1200, 800);

        Assert.Equal(120, bounds.X);
        Assert.Equal(80, bounds.Y);
        Assert.Equal(360, bounds.Width);
        Assert.Equal(240, bounds.Height);
    }

    [Fact]
    public void Clamp_LimitsOversizedFenceToDesktop()
    {
        var bounds = FenceBoundary.Clamp(50, 40, 1400, 900, 1200, 800);

        Assert.Equal(0, bounds.X);
        Assert.Equal(0, bounds.Y);
        Assert.Equal(1200, bounds.Width);
        Assert.Equal(800, bounds.Height);
    }
}
