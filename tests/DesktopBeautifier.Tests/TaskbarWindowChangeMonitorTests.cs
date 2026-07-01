using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class TaskbarWindowChangeMonitorTests
{
    [Theory]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    public void ShouldRefreshForWindowClass_MatchesTaskbarWindows(string className)
    {
        Assert.True(TaskbarWindowChangeMonitor.ShouldRefreshForWindowClass(className));
    }

    [Fact]
    public void ShouldRefreshForWindowClass_IgnoresNonTaskbarWindows()
    {
        Assert.False(TaskbarWindowChangeMonitor.ShouldRefreshForWindowClass("CabinetWClass"));
        Assert.False(TaskbarWindowChangeMonitor.ShouldRefreshForWindowClass(""));
    }

    [Fact]
    public void GetWindowClassName_WhenHandleIsInvalid_DoesNotThrow()
    {
        var className = TaskbarWindowChangeMonitor.GetWindowClassNameForTesting(IntPtr.Zero);

        Assert.Equal(string.Empty, className);
    }
}
