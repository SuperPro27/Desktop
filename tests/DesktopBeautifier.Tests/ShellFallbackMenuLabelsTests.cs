using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellFallbackMenuLabelsTests
{
    [Fact]
    public void Create_ReturnsDesktopIconFallbackCommands()
    {
        Assert.Equal(
            ["打开", "重命名", "打开文件位置", "属性"],
            ShellFallbackMenuLabels.Create());
    }
}
