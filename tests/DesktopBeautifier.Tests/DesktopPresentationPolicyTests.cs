using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopPresentationPolicyTests
{
    [Fact]
    public void Resolve_WhenVirtualDesktopIsReady_ShowsOnlyVirtualLayer()
    {
        var state = DesktopPresentationPolicy.Resolve(
            virtualDesktopRequested: true,
            nativeIconsHidden: true);

        Assert.True(state.ShowVirtualDesktop);
        Assert.False(state.ShowNativeDesktopIcons);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void Resolve_InSafeModeOrHideFailure_ShowsOnlyNativeLayer(
        bool virtualRequested,
        bool nativeIconsHidden)
    {
        var state = DesktopPresentationPolicy.Resolve(virtualRequested, nativeIconsHidden);

        Assert.False(state.ShowVirtualDesktop);
        Assert.True(state.ShowNativeDesktopIcons);
    }
}
