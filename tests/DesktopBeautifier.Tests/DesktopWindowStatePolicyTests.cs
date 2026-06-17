using System.Windows;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopWindowStatePolicyTests
{
    [Fact]
    public void ShouldRestore_ReturnsTrueOnlyForMinimizedWindow()
    {
        Assert.True(DesktopWindowStatePolicy.ShouldRestore(WindowState.Minimized));
        Assert.False(DesktopWindowStatePolicy.ShouldRestore(WindowState.Normal));
        Assert.False(DesktopWindowStatePolicy.ShouldRestore(WindowState.Maximized));
    }
}
