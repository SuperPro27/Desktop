using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMemberDragSessionTests
{
    [Fact]
    public void LostDrop_OnDesktopOutsideFence_ReleasesMember()
    {
        var session = new FenceMemberDragSession("fence", "item");

        Assert.True(session.ShouldReleaseToDesktop(false, true, false));
    }

    [Fact]
    public void HandledDrop_DoesNotRunFallbackRelease()
    {
        var session = new FenceMemberDragSession("fence", "item");

        Assert.False(session.ShouldReleaseToDesktop(true, true, false));
    }

    [Fact]
    public void Escape_DoesNotReleaseMember()
    {
        var session = new FenceMemberDragSession("fence", "item");
        session.Cancel();

        Assert.False(session.ShouldReleaseToDesktop(false, true, false));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void NonDesktopOrFenceTarget_DoesNotRelease(bool isDesktop, bool isInsideFence)
    {
        var session = new FenceMemberDragSession("fence", "item");

        Assert.False(session.ShouldReleaseToDesktop(false, isDesktop, isInsideFence));
    }
}
