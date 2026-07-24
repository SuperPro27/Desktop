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

    [Fact]
    public void UpdateResizeFromPointer_UsesAbsoluteDisplacementFromDragStart()
    {
        var initial = new FenceBounds(10, 20, 360, 240);
        var session = new FenceDragSession(initial, FenceSnapMode.Resize);

        session.UpdateResizeFromPointer(100, 200, 240, 270);

        Assert.Equal(500, session.LatestBounds.Width);
        Assert.Equal(310, session.LatestBounds.Height);
        Assert.Equal(initial.X, session.LatestBounds.X);
        Assert.Equal(initial.Y, session.LatestBounds.Y);

        session.UpdateResizeFromPointer(100, 200, 100, 200);

        Assert.Equal(initial, session.LatestBounds);
    }
}
