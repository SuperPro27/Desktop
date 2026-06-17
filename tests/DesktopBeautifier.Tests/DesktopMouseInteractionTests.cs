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
}
