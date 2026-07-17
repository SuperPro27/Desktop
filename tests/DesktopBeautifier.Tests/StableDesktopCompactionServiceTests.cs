using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class StableDesktopCompactionServiceTests
{
    [Fact]
    public void FindVisibleMemberPositions_ExcludesParkedMembersOutsideAllMonitors()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].Items.Add(new FenceItemConfig { ShellIdentity = "visible" });
        config.Fences[0].Items.Add(new FenceItemConfig { ShellIdentity = "parked" });
        var snapshot = new NativeDesktopSnapshot(
            [
                new NativeDesktopItem("visible", "visible", new NativeDesktopPoint(80, 80)),
                new NativeDesktopItem("parked", "parked", new NativeDesktopPoint(9000, 9000)),
                new NativeDesktopItem("loose", "loose", new NativeDesktopPoint(160, 80))
            ],
            new NativeDesktopPoint(80, 80),
            new NativeDesktopPoint(0, 0),
            false);
        var desktop = MonitorLayoutService.CreateLayout(
            [new MonitorWorkArea("primary", true, 0, 0, 1920, 1080)]);

        var positions = StableDesktopCompactionService.FindVisibleMemberPositions(
            config,
            snapshot,
            desktop);

        Assert.Equal([new NativeDesktopPoint(80, 80)], positions);
    }

    [Fact]
    public void VacatedMemberSlot_ShiftsFollowingLooseItemsForward()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 900;
        config.Fences[0].Y = 100;
        config.Fences[0].Items.Add(new FenceItemConfig { ShellIdentity = "member" });
        var snapshot = new NativeDesktopSnapshot(
            [
                new NativeDesktopItem("member", "member", new NativeDesktopPoint(0, 0)),
                new NativeDesktopItem("one", "one", new NativeDesktopPoint(0, 80)),
                new NativeDesktopItem("two", "two", new NativeDesktopPoint(0, 160)),
                new NativeDesktopItem("three", "three", new NativeDesktopPoint(0, 240))
            ],
            new NativeDesktopPoint(80, 80),
            new NativeDesktopPoint(0, 0),
            false);
        var desktop = MonitorLayoutService.CreateLayout(
            [new MonitorWorkArea("primary", true, 0, 0, 1920, 1080)]);

        var moves = StableDesktopCompactionService.CreateMoves(
            config,
            snapshot,
            desktop,
            [new NativeDesktopPoint(0, 0)]);

        Assert.Equal(new NativeDesktopPoint(0, 0), moves["one"]);
        Assert.Equal(new NativeDesktopPoint(0, 80), moves["two"]);
        Assert.Equal(new NativeDesktopPoint(0, 160), moves["three"]);
    }

    [Fact]
    public void VacancyOnAnotherMonitor_DoesNotMoveUnrelatedMonitorItems()
    {
        var config = AppConfig.CreateDefault();
        config.Fences[0].Items.Add(new FenceItemConfig { ShellIdentity = "member" });
        var snapshot = new NativeDesktopSnapshot(
            [
                new NativeDesktopItem("member", "member", new NativeDesktopPoint(0, 0)),
                new NativeDesktopItem("left", "left", new NativeDesktopPoint(80, 0)),
                new NativeDesktopItem("right", "right", new NativeDesktopPoint(1100, 0))
            ],
            new NativeDesktopPoint(80, 80),
            new NativeDesktopPoint(-1000, 0),
            false);
        var desktop = MonitorLayoutService.CreateLayout(
            [
                new MonitorWorkArea("left", false, -1000, 0, 1000, 800),
                new MonitorWorkArea("primary", true, 0, 0, 1000, 800)
            ]);

        var moves = StableDesktopCompactionService.CreateMoves(
            config,
            snapshot,
            desktop,
            [new NativeDesktopPoint(0, 0)]);

        Assert.DoesNotContain("right", moves.Keys);
    }
}
