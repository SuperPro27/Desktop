using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class MonitorLayoutServiceTests
{
    [Fact]
    public void CreateLayout_WithLeftMonitor_IncludesNegativeVirtualBounds()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);

        Assert.Equal("primary", layout.PrimaryMonitorId);
        Assert.Equal(-1280, layout.VirtualBounds.X);
        Assert.Equal(0, layout.VirtualBounds.Y);
        Assert.Equal(3200, layout.VirtualBounds.Width);
        Assert.Equal(1032, layout.VirtualBounds.Height);
    }

    [Fact]
    public void CreateLayout_WithTopMonitor_IncludesNegativeTop()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("top", false, 0, -900, 1600, 900, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);

        Assert.Equal(0, layout.VirtualBounds.X);
        Assert.Equal(-900, layout.VirtualBounds.Y);
        Assert.Equal(1920, layout.VirtualBounds.Width);
        Assert.Equal(1932, layout.VirtualBounds.Height);
    }

    [Fact]
    public void SaveCanvasBounds_SelectsMonitorWithLargestIntersection()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);
        var fence = new FenceConfig
        {
            MonitorId = "primary",
            X = 80,
            Y = 80,
            Width = 360,
            Height = 240
        };

        MonitorLayoutService.SaveCanvasBounds(fence, new FenceBounds(100, 90, 360, 240), layout);

        Assert.Equal("left", fence.MonitorId);
        Assert.Equal(100, fence.X);
        Assert.Equal(90, fence.Y);
    }

    [Fact]
    public void ToCanvasBounds_WhenSavedMonitorIsMissing_UsesPrimaryVisibleArea()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1200, 800, 1)
        ]);
        var fence = new FenceConfig
        {
            MonitorId = "missing",
            X = 1100,
            Y = 760,
            Width = 360,
            Height = 240
        };

        var bounds = MonitorLayoutService.ToCanvasBounds(fence, layout);

        Assert.Equal(840, bounds.X);
        Assert.Equal(560, bounds.Y);
        Assert.Equal(360, bounds.Width);
        Assert.Equal(240, bounds.Height);
    }

    [Fact]
    public void ScaleLayout_ConvertsSystemPixelsToWpfLogicalUnits()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1600, 952, 1)
        ]);

        var scaled = MonitorLayoutService.ScaleLayout(layout, 0.8, 0.8);

        Assert.Equal("primary", scaled.PrimaryMonitorId);
        Assert.Equal(1280, scaled.VirtualBounds.Width);
        Assert.Equal(761.6, scaled.VirtualBounds.Height, 3);
        var area = Assert.Single(scaled.WorkAreas);
        Assert.Equal(1280, area.Width);
        Assert.Equal(761.6, area.Height, 3);
    }
}
