using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuInteractionPolicyTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ShouldOpenFenceMenuForRightClick_OnlyOpensOutsideFenceItem(bool isFenceItemSource, bool expected)
    {
        var shouldOpen = FenceMenuInteractionPolicy.ShouldOpenFenceMenuForRightClick(isFenceItemSource);

        Assert.Equal(expected, shouldOpen);
    }
}
