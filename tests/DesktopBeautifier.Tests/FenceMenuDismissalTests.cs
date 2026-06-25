using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuDismissalTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void ShouldDismissForGlobalMouseDown_ClosesOnlyVisibleMenuWhenClickIsOutside(
        bool isMenuVisible,
        bool isPointInsideMenu,
        bool expected)
    {
        Assert.Equal(
            expected,
            FenceMenuDismissal.ShouldDismissForGlobalMouseDown(isMenuVisible, isPointInsideMenu));
    }
}
