using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopDragSurfaceTests
{
    [Fact]
    public void GetBrush_ReturnsTransparentWhenInternalDragIsInactive()
    {
        var brush = DesktopDragSurface.GetBrush(isInternalDragActive: false);

        Assert.Same(System.Windows.Media.Brushes.Transparent, brush);
    }

    [Fact]
    public void GetBrush_ReturnsHitTestableBrushWhenInternalDragIsActive()
    {
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(
            DesktopDragSurface.GetBrush(isInternalDragActive: true));

        Assert.Equal(1, brush.Color.A);
        Assert.Equal(0, brush.Color.R);
        Assert.Equal(0, brush.Color.G);
        Assert.Equal(0, brush.Color.B);
    }
}
