using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeFenceChromeHitTestTests
{
    private static readonly FenceBounds Fence = new(100, 80, 300, 220);

    [Theory]
    [InlineData(120, 90)]
    [InlineData(390, 90)]
    [InlineData(390, 290)]
    public void IsInteractivePoint_ReturnsTrueForHeaderAndResizeHandle(double x, double y)
    {
        Assert.True(NativeFenceChromeHitTest.IsInteractivePoint([Fence], x, y));
    }

    [Theory]
    [InlineData(120, 150)]
    [InlineData(250, 250)]
    [InlineData(500, 500)]
    public void IsInteractivePoint_ReturnsFalseForBodyAndOutside(double x, double y)
    {
        Assert.False(NativeFenceChromeHitTest.IsInteractivePoint([Fence], x, y));
    }
}
