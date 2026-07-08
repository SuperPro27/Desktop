using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopMouseInteractionTests
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void ShouldOpenFromMouseDown_OnlyOpensDoubleClickOrMore(int clickCount, bool expected)
    {
        Assert.Equal(expected, DesktopMouseInteraction.ShouldOpenFromMouseDown(clickCount));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void ShouldClearSelection_ClearsBlankAreaOutsideIcons(
        bool isInsideIcon,
        bool isInsideFence,
        bool expected)
    {
        Assert.Equal(expected, DesktopMouseInteraction.ShouldClearSelection(isInsideIcon, isInsideFence));
    }

    [Theory]
    [InlineData(false, false, false, false, true)]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, false, false, true, false)]
    public void ShouldClearSelection_OnlyClearsTrueDesktopBlankClicks(
        bool isInsideIcon,
        bool isInsideFence,
        bool isInsideMenu,
        bool isDragging,
        bool expected)
    {
        Assert.Equal(
            expected,
            DesktopMouseInteraction.ShouldClearSelection(
                isInsideIcon,
                isInsideFence,
                isInsideMenu,
                isDragging));
    }

    [Theory]
    [InlineData(false, false, false, false, false, true)]
    [InlineData(false, true, true, false, false, true)]
    [InlineData(true, true, true, false, false, false)]
    [InlineData(false, true, false, false, false, false)]
    [InlineData(false, false, false, true, false, false)]
    [InlineData(false, false, false, false, true, false)]
    public void ShouldClearSelectionFromMouseDown_ClearsDesktopAndFenceContentBlankOnly(
        bool isInsideIcon,
        bool isInsideFence,
        bool isFenceContentBlank,
        bool isInsideMenu,
        bool isDragging,
        bool expected)
    {
        Assert.Equal(
            expected,
            DesktopMouseInteraction.ShouldClearSelectionFromMouseDown(
                isInsideIcon,
                isInsideFence,
                isFenceContentBlank,
                isInsideMenu,
                isDragging));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ShouldStartKeyboardSession_SkipsFenceMenuClicks(bool isInsideMenu, bool expected)
    {
        Assert.Equal(expected, DesktopMouseInteraction.ShouldStartKeyboardSession(isInsideMenu));
    }

    [Theory]
    [InlineData(false, false, false, false, true)]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, false, false, true, false)]
    public void ShouldOpenDesktopMenu_OnlyOpensOnTrueDesktopBlankRightClick(
        bool isInsideIcon,
        bool isInsideFence,
        bool isInsideMenu,
        bool isDragging,
        bool expected)
    {
        Assert.Equal(
            expected,
            DesktopMouseInteraction.ShouldOpenDesktopMenu(
                isInsideIcon,
                isInsideFence,
                isInsideMenu,
                isDragging));
    }
}
