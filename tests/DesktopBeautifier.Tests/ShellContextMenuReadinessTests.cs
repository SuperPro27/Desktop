using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellContextMenuReadinessTests
{
    [Fact]
    public void ShouldUseNativeMenu_ReturnsFalseBeforeWarmupCompletes()
    {
        Assert.False(ShellContextMenuReadiness.ShouldUseNativeMenu(isWarm: false));
    }

    [Fact]
    public void ShouldUseNativeMenu_ReturnsTrueAfterWarmupCompletes()
    {
        Assert.True(ShellContextMenuReadiness.ShouldUseNativeMenu(isWarm: true));
    }
}
