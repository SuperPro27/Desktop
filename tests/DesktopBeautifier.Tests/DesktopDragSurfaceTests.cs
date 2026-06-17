using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopDragSurfaceTests
{
    [Fact]
    public void GetBrush_ReturnsHitTestableBrushWhenHitTestingIsDisabled()
    {
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(
            DesktopDragSurface.GetBrush(isHitTestingEnabled: false));

        Assert.Equal(1, brush.Color.A);
        Assert.Equal(0, brush.Color.R);
        Assert.Equal(0, brush.Color.G);
        Assert.Equal(0, brush.Color.B);
    }

    [Fact]
    public void GetBrush_ReturnsHitTestableBrushWhenHitTestingIsEnabled()
    {
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(
            DesktopDragSurface.GetBrush(isHitTestingEnabled: true));

        Assert.Equal(1, brush.Color.A);
        Assert.Equal(0, brush.Color.R);
        Assert.Equal(0, brush.Color.G);
        Assert.Equal(0, brush.Color.B);
    }
}
