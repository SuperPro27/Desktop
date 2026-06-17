using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellFallbackMenuLabelsTests
{
    [Fact]
    public void Create_ReturnsOnlyDesktopIconFallbackCommands()
    {
        Assert.Equal(
            ["打开", "打开文件位置", "属性"],
            ShellFallbackMenuLabels.Create());
    }
}
