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

    [Fact]
    public void FromLayout_UsesVirtualWorkAreaAcrossMultipleMonitors()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);

        var bounds = DesktopWindowBounds.FromLayout(layout);

        Assert.Equal(-1280, bounds.Left);
        Assert.Equal(0, bounds.Top);
        Assert.Equal(3200, bounds.Width);
        Assert.Equal(1032, bounds.Height);
        Assert.Equal(1, bounds.DeviceScale);
    }

    [Fact]
    public void FromLayout_CarriesPrimaryDpiScaleForNativeWindowPlacement()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 3840, 2088, 1.5)
        ]);

        var bounds = DesktopWindowBounds.FromLayout(layout);

        Assert.Equal(2560, bounds.Width);
        Assert.Equal(1392, bounds.Height);
        Assert.Equal(1.5, bounds.DeviceScale);
    }
}
