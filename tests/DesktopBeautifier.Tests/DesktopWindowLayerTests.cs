using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopWindowLayerTests
{
    [Fact]
    public void ToDesktopLayerStyle_KeepsTopLevelWindow()
    {
        var wsPopup = unchecked((nint)0x80000000);
        var wsChild = (nint)0x40000000;
        var originalStyle = wsPopup | 0x10000000;

        var style = DesktopWindowLayer.ToDesktopLayerStyle(originalStyle);

        Assert.Equal(wsPopup, style & wsPopup);
        Assert.Equal(0, style & wsChild);
    }

    [Fact]
    public void ToDesktopLayerExtendedStyle_RemovesAppWindow()
    {
        var wsExAppWindow = (nint)0x00040000;
        var wsExToolWindow = (nint)0x00000080;

        var style = DesktopWindowLayer.ToDesktopLayerExtendedStyle(wsExAppWindow);

        Assert.Equal(0, style & wsExAppWindow);
        Assert.Equal(wsExToolWindow, style & wsExToolWindow);
    }

    [Fact]
    public void GetPlacementMode_UsesDesktopTopmostForShellForeground()
    {
        Assert.Equal(
            DesktopWindowPlacementMode.DesktopTopmost,
            DesktopWindowLayer.GetPlacementMode(
                ownHwnd: new IntPtr(1),
                foregroundHwnd: new IntPtr(2),
                isShellForeground: true));
    }

    [Fact]
    public void GetPlacementMode_UsesBehindApplicationForApplicationForeground()
    {
        Assert.Equal(
            DesktopWindowPlacementMode.BehindForegroundApplication,
            DesktopWindowLayer.GetPlacementMode(
                ownHwnd: new IntPtr(1),
                foregroundHwnd: new IntPtr(2),
                isShellForeground: false));
    }

    [Fact]
    public void GetPlacementMode_DoesNothingForOwnForeground()
    {
        Assert.Equal(
            DesktopWindowPlacementMode.None,
            DesktopWindowLayer.GetPlacementMode(
                ownHwnd: new IntPtr(1),
                foregroundHwnd: new IntPtr(1),
                isShellForeground: false));
    }

    [Fact]
    public void ShouldDemoteForForegroundTransition_DoesNotDemoteForOwnWindow()
    {
        Assert.False(
            DesktopWindowLayer.ShouldDemoteForForegroundTransition(
                ownHwnd: new IntPtr(1),
                previousForegroundHwnd: new IntPtr(2),
                currentForegroundHwnd: new IntPtr(1),
                isShellForeground: false));
    }

    [Fact]
    public void ShouldDemoteForForegroundTransition_DoesNotDemoteForShellForeground()
    {
        Assert.False(
            DesktopWindowLayer.ShouldDemoteForForegroundTransition(
                ownHwnd: new IntPtr(1),
                previousForegroundHwnd: new IntPtr(1),
                currentForegroundHwnd: new IntPtr(2),
                isShellForeground: true));
    }

    [Fact]
    public void ShouldDemoteForForegroundTransition_DemotesOnlyWhenApplicationForegroundChanges()
    {
        Assert.False(
            DesktopWindowLayer.ShouldDemoteForForegroundTransition(
                ownHwnd: new IntPtr(1),
                previousForegroundHwnd: new IntPtr(2),
                currentForegroundHwnd: new IntPtr(2),
                isShellForeground: false));

        Assert.True(
            DesktopWindowLayer.ShouldDemoteForForegroundTransition(
                ownHwnd: new IntPtr(1),
                previousForegroundHwnd: new IntPtr(1),
                currentForegroundHwnd: new IntPtr(2),
                isShellForeground: false));
    }

    [Fact]
    public void ShouldDemoteForForegroundTransition_DemotesTopmostWindowEvenWhenForegroundIsUnchanged()
    {
        Assert.True(
            DesktopWindowLayer.ShouldDemoteForForegroundTransition(
                ownHwnd: new IntPtr(1),
                previousForegroundHwnd: new IntPtr(2),
                currentForegroundHwnd: new IntPtr(2),
                isShellForeground: false,
                isWindowTopmost: true));
    }

    [Fact]
    public void ShouldDemoteForForegroundTransition_DemotesWindowAboveForegroundEvenWhenForegroundIsUnchanged()
    {
        Assert.True(
            DesktopWindowLayer.ShouldDemoteForForegroundTransition(
                ownHwnd: new IntPtr(1),
                previousForegroundHwnd: new IntPtr(2),
                currentForegroundHwnd: new IntPtr(2),
                isShellForeground: false,
                isWindowAboveForeground: true));
    }
}
