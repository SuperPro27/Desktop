using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuWarmupPolicyTests
{
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, true)]
    [InlineData(2, false, true)]
    [InlineData(1, true, false)]
    public void ShouldWarmUp_ReturnsTrueOnlyWhenFenceExistsAndNotWarmed(
        int fenceCount,
        bool hasWarmed,
        bool expected)
    {
        var shouldWarm = FenceMenuWarmupPolicy.ShouldWarmUp(fenceCount, hasWarmed);

        Assert.Equal(expected, shouldWarm);
    }
}
