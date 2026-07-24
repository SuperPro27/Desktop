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
    public void ToDesktopHostChildStyle_UsesVisibleChildWindow()
    {
        var wsPopup = unchecked((nint)0x80000000);
        var wsChild = (nint)0x40000000;
        var wsVisible = (nint)0x10000000;

        var style = DesktopWindowLayer.ToDesktopHostChildStyle(wsPopup);

        Assert.Equal(0, style & wsPopup);
        Assert.Equal(wsChild, style & wsChild);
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
    public void NeedsTopLevelRepair_ReturnsFalseForHealthyDesktopLayer()
    {
        var wsPopup = unchecked((nint)0x80000000);
        var wsVisible = (nint)0x10000000;
        var wsExToolWindow = (nint)0x00000080;
        var wsExNoActivate = (nint)0x08000000;

        var needsRepair = DesktopWindowLayer.NeedsTopLevelRepair(
            wsPopup | wsVisible,
            wsExToolWindow | wsExNoActivate,
            hasParent: false);

        Assert.False(needsRepair);
    }

    [Fact]
    public void NeedsTopLevelRepair_ReturnsTrueForEmbeddedOrInteractiveLayer()
    {
        var wsChild = (nint)0x40000000;
        var wsVisible = (nint)0x10000000;
        var wsExAppWindow = (nint)0x00040000;

        Assert.True(DesktopWindowLayer.NeedsTopLevelRepair(wsChild | wsVisible, 0, hasParent: true));
        Assert.True(DesktopWindowLayer.NeedsTopLevelRepair(wsVisible, 0, hasParent: false));
        Assert.True(DesktopWindowLayer.NeedsTopLevelRepair(unchecked((nint)0x80000000) | wsVisible, wsExAppWindow, hasParent: false));
    }

    [Fact]
    public void ChooseDesktopHost_DoesNotEmbedIntoWorkerW()
    {
        var windows = new[]
        {
            new DesktopHostCandidate(new IntPtr(1), "Progman", true, false),
            new DesktopHostCandidate(new IntPtr(2), "WorkerW", false, true)
        };

        Assert.Equal(
            IntPtr.Zero,
            DesktopWindowLayer.ChooseDesktopHost(windows));
    }

    [Fact]
    public void ChooseDesktopHost_ReturnsZeroWhenOnlyShellViewHostsExist()
    {
        var windows = new[]
        {
            new DesktopHostCandidate(new IntPtr(1), "Progman", false, false),
            new DesktopHostCandidate(new IntPtr(2), "Progman", true, false),
            new DesktopHostCandidate(new IntPtr(3), "SHELLDLL_DefView", true, false)
        };

        Assert.Equal(
            IntPtr.Zero,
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

    [Fact]
    public void GetTopLevelWindowPlacement_DoesNotScaleDesktopWorkAreaCoordinates()
    {
        var placement = DesktopWindowLayer.GetTopLevelWindowPlacement(0, 0, 3200, 1904);

        Assert.Equal(0, placement.X);
        Assert.Equal(0, placement.Y);
        Assert.Equal(3200, placement.Width);
        Assert.Equal(1904, placement.Height);
    }

    [Fact]
    public void GetTopLevelWindowPlacement_ScalesWpfLogicalCoordinatesToDevicePixels()
    {
        var placement = DesktopWindowLayer.GetTopLevelWindowPlacement(0, 0, 800, 476, 2, 2);

        Assert.Equal(0, placement.X);
        Assert.Equal(0, placement.Y);
        Assert.Equal(1600, placement.Width);
        Assert.Equal(952, placement.Height);
    }

    [Fact]
    public void GetTopLevelWindowPlacement_ConvertsEffectiveWorkAreaOnce()
    {
        var placement = DesktopWindowLayer.GetTopLevelWindowPlacement(0, 0, 1600, 952, 2, 2);

        Assert.Equal(0, placement.X);
        Assert.Equal(0, placement.Y);
        Assert.Equal(3200, placement.Width);
        Assert.Equal(1904, placement.Height);
    }

    [Fact]
    public void GetChildWindowPlacement_SubtractsParentScreenOrigin()
    {
        var placement = DesktopWindowLayer.GetChildWindowPlacement(-1280, -24, 3200, 1056, -1280, -24);

        Assert.Equal(0, placement.X);
        Assert.Equal(0, placement.Y);
        Assert.Equal(3200, placement.Width);
        Assert.Equal(1056, placement.Height);
    }

    [Fact]
    public void ChooseDesktopLayerInsertAfter_UsesBottommostApplicationWindow()
    {
        var self = new IntPtr(10);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(new IntPtr(1), "Chrome_WidgetWin_1", 101, true, 1200, 900),
            new DesktopZOrderCandidate(new IntPtr(2), "CabinetWClass", 102, true, 800, 600),
            new DesktopZOrderCandidate(new IntPtr(3), "Progman", 103, true, 1600, 1000)
        };

        var insertAfter = DesktopWindowLayer.ChooseDesktopLayerInsertAfter(self, candidates);

        Assert.Equal(new IntPtr(2), insertAfter);
    }

    [Fact]
    public void ChooseDesktopLayerInsertAfter_IgnoresDesktopAndSelfWindows()
    {
        var self = new IntPtr(10);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(self, "HwndWrapper[DesktopBeautifier;;main]", Environment.ProcessId, true, 3200, 1000),
            new DesktopZOrderCandidate(new IntPtr(3), "WorkerW", 103, true, 1600, 1000),
            new DesktopZOrderCandidate(new IntPtr(4), "Shell_TrayWnd", 103, true, 1600, 48)
        };

        var insertAfter = DesktopWindowLayer.ChooseDesktopLayerInsertAfter(self, candidates);

        Assert.Equal(new IntPtr(4), insertAfter);
    }

    [Fact]
    public void ChooseDesktopLayerInsertAfter_IgnoresInvisibleOrEmptyWindows()
    {
        var candidates = new[]
        {
            new DesktopZOrderCandidate(new IntPtr(1), "Chrome_WidgetWin_1", 101, false, 1200, 900),
            new DesktopZOrderCandidate(new IntPtr(2), "CabinetWClass", 102, true, 0, 0)
        };

        var insertAfter = DesktopWindowLayer.ChooseDesktopLayerInsertAfter(new IntPtr(10), candidates);

        Assert.Equal(IntPtr.Zero, insertAfter);
    }

    [Fact]
    public void ChooseDesktopLayerInsertAfter_KeepsSameProcessAuxiliaryWindowAboveDesktopLayer()
    {
        var self = new IntPtr(10);
        var auxiliary = new IntPtr(11);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(
                auxiliary,
                "HwndWrapper[DesktopBeautifier;;settings]",
                Environment.ProcessId,
                true,
                640,
                520),
            new DesktopZOrderCandidate(self, "HwndWrapper[DesktopBeautifier;;desktop]", Environment.ProcessId, true, 3200, 1000),
            new DesktopZOrderCandidate(new IntPtr(4), "Shell_TrayWnd", 103, true, 1600, 48)
        };

        var insertAfter = DesktopWindowLayer.ChooseDesktopLayerInsertAfter(self, candidates);

        Assert.Equal(auxiliary, insertAfter);
    }

    [Fact]
    public void NeedsDesktopLayerZOrderRepair_ReturnsTrueWhenApplicationIsBelowDesktopLayer()
    {
        var self = new IntPtr(10);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(new IntPtr(1), "Chrome_WidgetWin_1", 101, true, 1200, 900),
            new DesktopZOrderCandidate(self, "HwndWrapper", Environment.ProcessId, true, 3200, 1000),
            new DesktopZOrderCandidate(new IntPtr(2), "CabinetWClass", 102, true, 800, 600)
        };

        Assert.True(DesktopWindowLayer.NeedsDesktopLayerZOrderRepair(self, candidates));
    }

    [Fact]
    public void NeedsDesktopLayerZOrderRepair_ReturnsTrueWhenSameProcessMenuIsBelowDesktopLayer()
    {
        var self = new IntPtr(10);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(self, "HwndWrapper[DesktopBeautifier;;desktop]", Environment.ProcessId, true, 3200, 1000),
            new DesktopZOrderCandidate(
                new IntPtr(11),
                "HwndWrapper[DesktopBeautifier;;menu]",
                Environment.ProcessId,
                true,
                190,
                218)
        };

        Assert.True(DesktopWindowLayer.NeedsDesktopLayerZOrderRepair(self, candidates));
    }

    [Fact]
    public void NeedsDesktopLayerZOrderRepair_ReturnsFalseWhenDesktopLayerIsBelowApplications()
    {
        var self = new IntPtr(10);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(new IntPtr(1), "Chrome_WidgetWin_1", 101, true, 1200, 900),
            new DesktopZOrderCandidate(new IntPtr(2), "CabinetWClass", 102, true, 800, 600),
            new DesktopZOrderCandidate(self, "HwndWrapper", Environment.ProcessId, true, 3200, 1000)
        };

        Assert.False(DesktopWindowLayer.NeedsDesktopLayerZOrderRepair(self, candidates));
    }

    [Fact]
    public void NeedsDesktopLayerZOrderRepair_ReturnsTrueWhenShellDesktopIsAboveDesktopLayer()
    {
        var self = new IntPtr(10);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(new IntPtr(3), "Progman", 103, true, 1600, 1000),
            new DesktopZOrderCandidate(self, "HwndWrapper", Environment.ProcessId, true, 3200, 1000)
        };

        Assert.True(DesktopWindowLayer.NeedsDesktopLayerZOrderRepair(self, candidates));
    }

    [Fact]
    public void NeedsDesktopLayerZOrderRepair_ReturnsFalseWhenDesktopLayerIsAboveShellDesktop()
    {
        var self = new IntPtr(10);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(self, "HwndWrapper", Environment.ProcessId, true, 3200, 1000),
            new DesktopZOrderCandidate(new IntPtr(3), "WorkerW", 103, true, 1600, 1000)
        };

        Assert.False(DesktopWindowLayer.NeedsDesktopLayerZOrderRepair(self, candidates));
    }

    [Fact]
    public void NeedsDesktopLayerZOrderRepair_RepairsSameProcessPopupBelowDesktopLayer()
    {
        var self = new IntPtr(10);
        var candidates = new[]
        {
            new DesktopZOrderCandidate(new IntPtr(1), "Chrome_WidgetWin_1", 101, true, 1200, 900),
            new DesktopZOrderCandidate(self, "HwndWrapper", Environment.ProcessId, true, 3200, 1000),
            new DesktopZOrderCandidate(new IntPtr(2), "HwndWrapper", Environment.ProcessId, true, 360, 600)
        };

        Assert.True(DesktopWindowLayer.NeedsDesktopLayerZOrderRepair(self, candidates));
    }
}
