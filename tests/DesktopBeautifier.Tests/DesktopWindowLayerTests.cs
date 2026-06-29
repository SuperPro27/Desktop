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
    public void GetChildWindowPlacement_PreservesVirtualDesktopOffset()
    {
        var placement = DesktopWindowLayer.GetChildWindowPlacement(-1280, -24, 3200, 1056);

        Assert.Equal(-1280, placement.X);
        Assert.Equal(-24, placement.Y);
        Assert.Equal(3200, placement.Width);
        Assert.Equal(1056, placement.Height);
    }
}
