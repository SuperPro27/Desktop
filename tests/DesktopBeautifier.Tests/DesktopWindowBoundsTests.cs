using System.Windows;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopWindowBoundsTests
{
    [Fact]
    public void FromWorkArea_UsesTaskbarSafeArea()
    {
        var bounds = DesktopWindowBounds.FromWorkArea(new Rect(0, 0, 1920, 1032));

        Assert.Equal(0, bounds.Left);
        Assert.Equal(0, bounds.Top);
        Assert.Equal(1920, bounds.Width);
        Assert.Equal(1032, bounds.Height);
    }

    [Fact]
    public void FromWorkArea_PreservesOffsetWhenTaskbarIsOnLeftOrTop()
    {
        var bounds = DesktopWindowBounds.FromWorkArea(new Rect(48, 24, 1872, 1056));

        Assert.Equal(48, bounds.Left);
        Assert.Equal(24, bounds.Top);
        Assert.Equal(1872, bounds.Width);
        Assert.Equal(1056, bounds.Height);
    }
}
