using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceDragSessionTests
{
    [Fact]
    public void TryTakeFrame_CoalescesUpdatesAndLimitsRenderingRate()
    {
        var session = new FenceDragSession(new FenceBounds(0, 0, 360, 240), FenceSnapMode.Move);
        session.Update(new FenceBounds(10, 0, 360, 240));
        session.Update(new FenceBounds(20, 0, 360, 240));

        Assert.True(session.TryTakeFrame(TimeSpan.FromMilliseconds(10), out var first));
        Assert.Equal(20, first.X);
        session.Update(new FenceBounds(30, 0, 360, 240));
        Assert.False(session.TryTakeFrame(TimeSpan.FromMilliseconds(18), out _));
        Assert.True(session.TryTakeFrame(TimeSpan.FromMilliseconds(26), out var second));
        Assert.Equal(30, second.X);
    }

    [Fact]
    public void Cancel_ReturnsOriginalBoundsWhileCommitReturnsLatestBounds()
    {
        var initial = new FenceBounds(10, 20, 360, 240);
        var session = new FenceDragSession(initial, FenceSnapMode.Move);
        session.Update(new FenceBounds(80, 90, 360, 240));

        Assert.Equal(initial, session.Cancel());

        var committed = new FenceDragSession(initial, FenceSnapMode.Move);
        committed.Update(new FenceBounds(80, 90, 360, 240));
        Assert.Equal(80, committed.Commit().X);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(240, 180)]
    [InlineData(-140, -90)]
    public void Resize_AlwaysUsesTotalPointerDeltaFromImmutableStart(double deltaX, double deltaY)
    {
        var initial = new FenceBounds(10, 20, 804.6667, 356);
        var session = new FenceDragSession(initial, FenceSnapMode.Resize, 500, 400);

        session.UpdateFromPointer(510, 410);
        session.UpdateFromPointer(500 + deltaX, 400 + deltaY);

        Assert.Equal(initial.X, session.LatestBounds.X);
        Assert.Equal(initial.Y, session.LatestBounds.Y);
        Assert.Equal(initial.Width + deltaX, session.LatestBounds.Width, 4);
        Assert.Equal(initial.Height + deltaY, session.LatestBounds.Height, 4);
    }

    [Fact]
    public void Move_BackgroundPreviewChangesCannotAccumulateIntoNextPointerUpdate()
    {
        var initial = new FenceBounds(100, 80, 360, 240);
        var session = new FenceDragSession(initial, FenceSnapMode.Move, 200, 200);
        session.UpdateFromPointer(240, 230);

        session.UpdateFromPointer(201, 201);

        Assert.Equal(101, session.LatestBounds.X);
        Assert.Equal(81, session.LatestBounds.Y);
        Assert.Equal(360, session.LatestBounds.Width);
        Assert.Equal(240, session.LatestBounds.Height);
    }

    [Fact]
    public void Completion_IsIdempotentAndCancelCannotOverwriteCommit()
    {
        var session = new FenceDragSession(
            new FenceBounds(0, 0, 360, 240),
            FenceSnapMode.Move,
            10,
            10);
        session.UpdateFromPointer(30, 40);

        var committed = session.Commit();

        Assert.Equal(committed, session.Commit());
        Assert.Equal(committed, session.Cancel());
        session.UpdateFromPointer(100, 100);
        Assert.Equal(committed, session.LatestBounds);
    }

    [Fact]
    public void InteractionCoordinator_DefersNativeTicksAndUsesLatestStableTopology()
    {
        var coordinator = new FenceLayoutInteractionCoordinator();
        var first = Layout("first", 1920, 1080);
        var latest = Layout("latest", 2560, 1440);

        Assert.True(coordinator.Begin());
        Assert.True(coordinator.DeferNativeSync());
        Assert.True(coordinator.DeferNativeSync());
        Assert.True(coordinator.DeferStableTopology(first));
        Assert.True(coordinator.DeferStableTopology(latest));

        var completion = coordinator.Complete();

        Assert.True(completion.WasActive);
        Assert.True(completion.NativeSyncPending);
        Assert.Same(latest, completion.StableTopology);
        Assert.False(coordinator.IsActive);
        Assert.False(coordinator.Complete().WasActive);
    }

    private static DesktopLayout Layout(string id, double width, double height) =>
        MonitorLayoutService.CreateLayout(
            [new MonitorWorkArea(id, true, 0, 0, width, height, 1)]);
}
