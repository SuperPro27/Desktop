using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopMenuModelTests
{
    [Fact]
    public void Create_ContainsExpectedDesktopBlankMenuItems()
    {
        var menu = DesktopMenuModel.Create(hideNativeDesktopIcons: true, startWithWindows: false);

        Assert.Equal(
            [
                DesktopMenuItemKind.NewFence,
                DesktopMenuItemKind.RefreshDesktop,
                DesktopMenuItemKind.Settings,
                DesktopMenuItemKind.ToggleNativeDesktopIcons,
                DesktopMenuItemKind.ToggleStartWithWindows
            ],
            menu.Items.Select(item => item.Kind));
        Assert.Equal(
            ["新建分区", "刷新桌面", "设置", "显示桌面图标", "开机启动"],
            menu.Items.Select(item => item.Label));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Create_ShowDesktopIconsCheckStateFollowsNativeDesktopVisibility(
        bool hideNativeDesktopIcons,
        bool expectedChecked)
    {
        var item = DesktopMenuModel.Create(hideNativeDesktopIcons, startWithWindows: false)
            .Items.Single(item => item.Kind == DesktopMenuItemKind.ToggleNativeDesktopIcons);

        Assert.Equal(expectedChecked, item.IsChecked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_StartWithWindowsCheckStateFollowsConfig(bool startWithWindows)
    {
        var item = DesktopMenuModel.Create(hideNativeDesktopIcons: true, startWithWindows)
            .Items.Single(item => item.Kind == DesktopMenuItemKind.ToggleStartWithWindows);

        Assert.Equal(startWithWindows, item.IsChecked);
    }
}
