using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeDesktopMembershipSyncPolicyTests
{
    [Fact]
    public void ShouldSynchronize_ReturnsTrueForNativeIconDropOnDesktopBody()
    {
        Assert.True(NativeDesktopMembershipSyncPolicy.ShouldSynchronize(
            isLayoutMode: false,
            isFenceChromePoint: false));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ShouldSynchronize_DoesNotReclassifyWhileEditingFenceChrome(
        bool isLayoutMode,
        bool isFenceChromePoint)
    {
        Assert.False(NativeDesktopMembershipSyncPolicy.ShouldSynchronize(
            isLayoutMode,
            isFenceChromePoint));
    }
}
