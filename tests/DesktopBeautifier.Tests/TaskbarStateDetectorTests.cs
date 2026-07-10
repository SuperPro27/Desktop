using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class TaskbarStateDetectorTests
{
    [Fact]
    public void DetectFromWindows_DetectsSearchFromVisibleNonForegroundWindow()
    {
        var foreground = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "Chrome_WidgetWin_1",
            ProcessName: "chrome");
        var search = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "Windows.UI.Core.CoreWindow",
            ProcessName: "SearchHost");

        var state = TaskbarStateDetector.DetectFromWindows(foreground, [foreground, search], isBatterySaver: false);

        Assert.True(state.HasVisibleWindow);
        Assert.True(state.IsSearchOpened);
    }

    [Fact]
    public void DetectFromWindows_DetectsStartFromVisibleNonForegroundWindowWithoutCreatingVisibleWindowState()
    {
        var desktop = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "Progman",
            ProcessName: "explorer");
        var start = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "Windows.UI.Core.CoreWindow",
            ProcessName: "StartMenuExperienceHost");

        var state = TaskbarStateDetector.DetectFromWindows(desktop, [desktop, start], isBatterySaver: false);

        Assert.False(state.HasVisibleWindow);
        Assert.True(state.IsStartOpened);
    }

    [Fact]
    public void DetectFromWindows_DetectsTaskViewFromVisibleNonForegroundWindow()
    {
        var desktop = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "WorkerW",
            ProcessName: "explorer");
        var taskView = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "MultitaskingViewFrame",
            ProcessName: "explorer");

        var state = TaskbarStateDetector.DetectFromWindows(desktop, [desktop, taskView], isBatterySaver: false);

        Assert.True(state.IsTaskViewOpened);
    }

    [Fact]
    public void DetectFromWindows_DoesNotTreatDesktopBeautifierOverlayAsVisibleWindow()
    {
        var foreground = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "HwndWrapper[DesktopBeautifier;;main]",
            ProcessName: "DesktopBeautifier");

        var state = TaskbarStateDetector.DetectFromWindows(foreground, [foreground], isBatterySaver: false);

        Assert.False(state.HasVisibleWindow);
        Assert.False(state.HasMaximizedWindow);
    }

    [Fact]
    public void DetectFromWindows_DoesNotTreatGenericShellExperienceHostWindowAsStartMenu()
    {
        var desktop = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "Progman",
            ProcessName: "explorer");
        var shellWindow = new TaskbarWindowSnapshot(
            IsVisible: true,
            IsMaximized: false,
            ClassName: "Windows.UI.Core.CoreWindow",
            ProcessName: "ShellExperienceHost");

        var state = TaskbarStateDetector.DetectFromWindows(desktop, [desktop, shellWindow], isBatterySaver: false);

        Assert.False(state.IsStartOpened);
    }

    [Theory]
    [InlineData("Windows.UI.Core.CoreWindow", "SearchHost", true)]
    [InlineData("MultitaskingViewFrame", "explorer", true)]
    [InlineData("Chrome_WidgetWin_1", "chrome", false)]
    [InlineData("WorkerW", "explorer", false)]
    public void IsDynamicShellCandidate_FiltersUnrelatedVisibleWindows(
        string className,
        string processName,
        bool expected)
    {
        Assert.Equal(expected, TaskbarStateDetector.IsDynamicShellCandidate(className, processName));
    }
}
