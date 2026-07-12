using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class LooseDesktopIconAvoidanceServiceTests
{
    [Fact]
    public void ConflictingLooseItem_MovesToSafeGridOutsideFence()
    {
        var snapshot = new NativeDesktopSnapshot(
            [
                new NativeDesktopItem("member", "member", new NativeDesktopPoint(100, 100)),
                new NativeDesktopItem("loose", "loose", new NativeDesktopPoint(100, 100))
            ],
            new NativeDesktopPoint(80, 80),
            new NativeDesktopPoint(0, 0),
            false);
        var state = new NativeFenceLayoutState(
            1,
            [new NativeFenceContentBounds("fence", 80, 80, 320, 320)],
            [new NativeFenceMemberPlacement("member", "fence", 0, 100, 100, 100, 100, 180, 180)]);
        var desktop = MonitorLayoutService.CreateLayout(
            [new MonitorWorkArea("primary", true, 0, 0, 800, 600)]);

        var moves = LooseDesktopIconAvoidanceService.CreateMoves(snapshot, state, desktop);

        var target = Assert.Single(moves);
        Assert.Equal("loose", target.Key);
        Assert.False(target.Value.X >= 80 && target.Value.X < 320 &&
            target.Value.Y >= 80 && target.Value.Y < 320);
    }

    [Fact]
    public void NonConflictingLooseItem_IsNotMoved()
    {
        var snapshot = new NativeDesktopSnapshot(
            [
                new NativeDesktopItem("member", "member", new NativeDesktopPoint(100, 100)),
                new NativeDesktopItem("loose", "loose", new NativeDesktopPoint(500, 400))
            ],
            new NativeDesktopPoint(80, 80),
            new NativeDesktopPoint(0, 0),
            false);
        var state = new NativeFenceLayoutState(
            1,
            [new NativeFenceContentBounds("fence", 80, 80, 320, 320)],
            [new NativeFenceMemberPlacement("member", "fence", 0, 100, 100, 100, 100, 180, 180)]);
        var desktop = MonitorLayoutService.CreateLayout(
            [new MonitorWorkArea("primary", true, 0, 0, 800, 600)]);

        Assert.Empty(LooseDesktopIconAvoidanceService.CreateMoves(snapshot, state, desktop));
    }

    [Fact]
    public void NegativeMonitorCoordinates_RemainValidViewCoordinates()
    {
        var snapshot = new NativeDesktopSnapshot(
            [
                new NativeDesktopItem("member", "member", new NativeDesktopPoint(100, 100)),
                new NativeDesktopItem("loose", "loose", new NativeDesktopPoint(100, 100))
            ],
            new NativeDesktopPoint(80, 80),
            new NativeDesktopPoint(-800, 0),
            false);
        var state = new NativeFenceLayoutState(
            1,
            [new NativeFenceContentBounds("fence", -720, 80, -480, 320)],
            [new NativeFenceMemberPlacement("member", "fence", 0, 100, 100, -700, 100, -620, 180)]);
        var desktop = MonitorLayoutService.CreateLayout(
            [
                new MonitorWorkArea("left", false, -800, 0, 800, 600),
                new MonitorWorkArea("primary", true, 0, 0, 800, 600)
            ]);

        var target = Assert.Single(LooseDesktopIconAvoidanceService.CreateMoves(snapshot, state, desktop)).Value;

        Assert.InRange(target.X, 0, 1520);
        Assert.InRange(target.Y, 0, 520);
    }

    [Fact]
    public void OverlappingLooseItems_MoveLaterItemToAnotherGridSlot()
    {
        var snapshot = new NativeDesktopSnapshot(
            [
                new NativeDesktopItem("member", "member", new NativeDesktopPoint(400, 300)),
                new NativeDesktopItem("existing", "existing", new NativeDesktopPoint(0, 0)),
                new NativeDesktopItem("new", "new", new NativeDesktopPoint(0, 0))
            ],
            new NativeDesktopPoint(80, 80),
            new NativeDesktopPoint(0, 0),
            false);
        var state = new NativeFenceLayoutState(
            1,
            [new NativeFenceContentBounds("fence", 400, 300, 640, 540)],
            [new NativeFenceMemberPlacement("member", "fence", 0, 400, 300, 400, 300, 480, 380)]);
        var desktop = MonitorLayoutService.CreateLayout(
            [new MonitorWorkArea("primary", true, 0, 0, 800, 600)]);

        var moves = LooseDesktopIconAvoidanceService.CreateMoves(snapshot, state, desktop);

        var moved = Assert.Single(moves);
        Assert.Equal("new", moved.Key);
        Assert.NotEqual(new NativeDesktopPoint(0, 0), moved.Value);
    }
}
