using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceItemCoverInteractionTests
{
    [Fact]
    public void ShouldLetCoverButtonHandlePreviewMouseDown_WhenSourceIsCoverButton()
    {
        Assert.True(FenceItemCoverInteraction.ShouldLetCoverButtonHandlePreviewMouseDown(true));
    }

    [Fact]
    public void ShouldLetCoverButtonHandlePreviewMouseDown_WhenSourceIsNotCoverButton_ReturnsFalse()
    {
        Assert.False(FenceItemCoverInteraction.ShouldLetCoverButtonHandlePreviewMouseDown(false));
    }
}
