using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceChromeButtonLabelsTests
{
    [Fact]
    public void CreateDeleteFenceConfirmation_UsesChineseText()
    {
        var confirmation = FenceChromeButtonLabels.CreateDeleteFenceConfirmation();

        Assert.Equal("只会移除这个分区，不会删除里面的桌面图标或文件。确定删除吗？", confirmation.Message);
        Assert.Equal("删除分区", confirmation.Title);
    }

    [Fact]
    public void CloseButtonContent_UsesCloseSymbol()
    {
        Assert.Equal("×", FenceChromeButtonLabels.CloseButtonContent);
    }
}
