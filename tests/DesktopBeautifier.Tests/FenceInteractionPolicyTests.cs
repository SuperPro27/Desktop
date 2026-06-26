using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceInteractionPolicyTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void ShouldCloseFenceMenuForGlobalMouseDown_ClosesOnlyOpenMenuOutsideMenu(
        bool isMenuOpen,
        bool isPointerInsideMenu,
        bool expected)
    {
        var shouldClose = FenceInteractionPolicy.ShouldCloseFenceMenuForGlobalMouseDown(
            isMenuOpen,
            isPointerInsideMenu);

        Assert.Equal(expected, shouldClose);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ShouldEndKeyboardSessionForGlobalMouseDown_EndsWhenPointerLeavesMainWindow(
        bool isPointerInsideMainWindow,
        bool expected)
    {
        var shouldEnd = FenceInteractionPolicy.ShouldEndKeyboardSessionForGlobalMouseDown(isPointerInsideMainWindow);

        Assert.Equal(expected, shouldEnd);
    }

    [Fact]
    public void ShouldEndKeyboardSessionOnWindowDeactivated_ReturnsTrue()
    {
        Assert.True(FenceInteractionPolicy.ShouldEndKeyboardSessionOnWindowDeactivated());
    }

    [Fact]
    public void ShouldUseGlobalHooksForFenceMenu_ReturnsFalse()
    {
        Assert.False(FenceInteractionPolicy.ShouldUseGlobalHooksForFenceMenu());
    }

    [Fact]
    public void ShouldCloseFenceMenuOnWindowDeactivated_ReturnsTrue()
    {
        Assert.True(FenceInteractionPolicy.ShouldCloseFenceMenuOnWindowDeactivated());
    }

    [Fact]
    public void ShouldSuspendDesktopKeyboardHooksForFenceMenu_ReturnsTrue()
    {
        Assert.True(FenceInteractionPolicy.ShouldSuspendDesktopKeyboardHooksForFenceMenu());
    }

    [Fact]
    public void ShouldKeepKeyboardHookForFenceMenu_ReturnsTrue()
    {
        Assert.True(FenceInteractionPolicy.ShouldKeepKeyboardHookForFenceMenu());
    }
}
