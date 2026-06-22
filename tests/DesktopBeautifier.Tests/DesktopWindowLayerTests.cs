using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopWindowLayerTests
{
    [Fact]
    public void ToDesktopLayerStyle_UsesVisiblePopupWindow()
    {
        var wsPopup = unchecked((nint)0x80000000);
        var wsChild = (nint)0x40000000;
        var wsVisible = (nint)0x10000000;
        var originalStyle = wsChild | wsVisible;

        var style = DesktopWindowLayer.ToDesktopLayerStyle(originalStyle);

        Assert.Equal(wsPopup, style & wsPopup);
        Assert.Equal(0, style & wsChild);
        Assert.Equal(wsVisible, style & wsVisible);
    }

    [Fact]
    public void ToDesktopLayerExtendedStyle_RemovesAppWindowAndTopmost()
    {
        var wsExAppWindow = (nint)0x00040000;
        var wsExTopmost = (nint)0x00000008;
        var wsExToolWindow = (nint)0x00000080;
        var wsExNoActivate = (nint)0x08000000;

        var style = DesktopWindowLayer.ToDesktopLayerExtendedStyle(wsExAppWindow | wsExTopmost);

        Assert.Equal(0, style & wsExAppWindow);
        Assert.Equal(0, style & wsExTopmost);
        Assert.Equal(wsExToolWindow, style & wsExToolWindow);
        Assert.Equal(wsExNoActivate, style & wsExNoActivate);
    }

    [Fact]
    public void ChooseDesktopHost_PrefersDrawableWorkerWOverProgman()
    {
        var windows = new[]
        {
            new DesktopHostCandidate(new IntPtr(1), "Progman", true, false),
            new DesktopHostCandidate(new IntPtr(2), "WorkerW", false, true)
        };

        Assert.Equal(
            new IntPtr(2),
            DesktopWindowLayer.ChooseDesktopHost(windows));
    }

    [Fact]
    public void ChooseDesktopHost_FallsBackToShellViewHost()
    {
        var windows = new[]
        {
            new DesktopHostCandidate(new IntPtr(1), "Progman", false, false),
            new DesktopHostCandidate(new IntPtr(2), "Progman", true, false),
            new DesktopHostCandidate(new IntPtr(3), "SHELLDLL_DefView", true, false)
        };

        Assert.Equal(
            new IntPtr(3),
            DesktopWindowLayer.ChooseDesktopHost(windows));
    }

    [Fact]
    public void ChooseDesktopHost_ReturnsZeroWhenNoShellViewExists()
    {
        Assert.Equal(
            IntPtr.Zero,
            DesktopWindowLayer.ChooseDesktopHost(
            [
                new DesktopHostCandidate(new IntPtr(1), "Progman", false, false),
                new DesktopHostCandidate(new IntPtr(2), "WorkerW", false, false)
            ]));
    }

    [Fact]
    public void GetChildWindowPlacement_UsesParentClientOrigin()
    {
        var placement = DesktopWindowLayer.GetChildWindowPlacement(1920, 1080);

        Assert.Equal(0, placement.X);
        Assert.Equal(0, placement.Y);
        Assert.Equal(1920, placement.Width);
        Assert.Equal(1080, placement.Height);
    }

    [Fact]
    public void GetPlacementDecision_BringsToDesktopLayerOnlyForDesktopForeground()
    {
        var decision = DesktopWindowLayer.GetPlacementDecision(
            new IntPtr(100),
            new IntPtr(200),
            "Progman",
            IntPtr.Zero);

        Assert.Equal(DesktopLayerPlacementMode.BringToDesktopLayer, decision.Mode);
    }

    [Fact]
    public void GetPlacementDecision_PlacesBehindNormalApplication()
    {
        var foreground = new IntPtr(200);

        var decision = DesktopWindowLayer.GetPlacementDecision(
            new IntPtr(100),
            foreground,
            "CabinetWClass",
            IntPtr.Zero);

        Assert.Equal(DesktopLayerPlacementMode.PlaceBehindForegroundApplication, decision.Mode);
        Assert.Equal(foreground, decision.InsertAfter);
    }

    [Fact]
    public void GetPlacementDecision_DoesNotRaiseWhenTaskbarIsForeground()
    {
        var previousApplication = new IntPtr(300);

        var decision = DesktopWindowLayer.GetPlacementDecision(
            new IntPtr(100),
            new IntPtr(200),
            "Shell_TrayWnd",
            previousApplication);

        Assert.Equal(DesktopLayerPlacementMode.PlaceBehindPreviousApplication, decision.Mode);
        Assert.Equal(previousApplication, decision.InsertAfter);
    }

    [Fact]
    public void GetPlacementDecision_DoesNotRaiseWhenOwnWindowIsForeground()
    {
        var own = new IntPtr(100);
        var previousApplication = new IntPtr(300);

        var decision = DesktopWindowLayer.GetPlacementDecision(
            own,
            own,
            "HwndWrapper",
            previousApplication);

        Assert.Equal(DesktopLayerPlacementMode.PlaceBehindPreviousApplication, decision.Mode);
        Assert.Equal(previousApplication, decision.InsertAfter);
    }

    [Fact]
    public void GetPlacementDecision_KeepsZOrderForShellForegroundWithoutPreviousApplication()
    {
        var decision = DesktopWindowLayer.GetPlacementDecision(
            new IntPtr(100),
            new IntPtr(200),
            "Shell_TrayWnd",
            IntPtr.Zero);

        Assert.Equal(DesktopLayerPlacementMode.KeepCurrentZOrder, decision.Mode);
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
