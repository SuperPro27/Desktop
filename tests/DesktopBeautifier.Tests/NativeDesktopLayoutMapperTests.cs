using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeDesktopLayoutMapperTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void Map_RoundTripsPositionAtSupportedDesktopDpi(double dpiScale)
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 3840, 2160, dpiScale)
        ]);
        var identity = ShellItemIdentity.FromFileSystemPath(
            @"C:\Users\name\Desktop\App.lnk");
        var snapshot = new NativeDesktopLayoutSnapshot(
            48,
            96,
            112,
            1,
            false,
            [new NativeDesktopItemPlacement(identity, 480, 336)],
            true,
            "captured");

        Assert.True(NativeDesktopLayoutMapper.TryMapToDesktopLayout(
            snapshot.Items[0],
            snapshot,
            layout,
            out var itemLayout));

        var roundTrip = NativeDesktopLayoutMapper.MapToNativePosition(itemLayout, layout);

        Assert.Equal(480, roundTrip.ScreenX);
        Assert.Equal(336, roundTrip.ScreenY);
    }

    [Fact]
    public void Map_RoundTripsNegativeMonitorPositionAcrossDifferentDpi()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1920, 0, 1920, 1080, 1.25),
            new MonitorWorkArea("primary", true, 0, 0, 3840, 2070, 1.5)
        ]);
        var identity = ShellItemIdentity.FromFileSystemPath(
            @"C:\Users\name\Desktop\App.lnk");
        var snapshot = new NativeDesktopLayoutSnapshot(
            48,
            100,
            120,
            1,
            false,
            [new NativeDesktopItemPlacement(identity, -1800, 100)],
            true,
            "captured");

        var mapped = NativeDesktopLayoutMapper.TryMapToDesktopLayout(
            snapshot.Items[0],
            snapshot,
            layout,
            out var itemLayout);
        var roundTrip = NativeDesktopLayoutMapper.MapToNativePosition(itemLayout, layout);

        Assert.True(mapped);
        Assert.Equal("left", itemLayout.MonitorId);
        Assert.Equal(96, itemLayout.X);
        Assert.Equal(80, itemLayout.Y);
        Assert.Equal(72, itemLayout.Width);
        Assert.Equal(84, itemLayout.Height);
        Assert.Equal(-1800, roundTrip.ScreenX);
        Assert.Equal(100, roundTrip.ScreenY);
    }

    [Fact]
    public void Map_SelectsNearestMonitorWhenPointFallsOutsideWorkArea()
    {
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1040, 1)
        ]);
        var identity = ShellItemIdentity.FromFileSystemPath(
            @"C:\Users\name\Desktop\App.lnk");
        var snapshot = new NativeDesktopLayoutSnapshot(
            48,
            94,
            112,
            1,
            false,
            [new NativeDesktopItemPlacement(identity, 20, 1060)],
            true,
            "captured");

        Assert.True(NativeDesktopLayoutMapper.TryMapToDesktopLayout(
            snapshot.Items[0],
            snapshot,
            layout,
            out var mapped));
        Assert.Equal("primary", mapped.MonitorId);
    }
}
