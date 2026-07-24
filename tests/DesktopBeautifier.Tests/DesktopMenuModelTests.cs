using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopMenuModelTests
{
    [Fact]
    public void Create_ContainsExpectedDesktopBlankMenuItems()
    {
        var menu = DesktopMenuModel.Create(
            hideNativeDesktopIcons: true,
            startWithWindows: false,
            autoArrangeDesktopIcons: true);

        Assert.Equal(
            [
                DesktopMenuItemKind.NewFence,
                DesktopMenuItemKind.RefreshDesktop,
                DesktopMenuItemKind.ToggleAutoArrangeDesktopIcons,
                DesktopMenuItemKind.Settings,
                DesktopMenuItemKind.ToggleNativeDesktopIcons,
                DesktopMenuItemKind.ToggleStartWithWindows
            ],
            menu.Items.Select(item => item.Kind));
        Assert.Equal(
            ["新建分区", "刷新桌面", "自动排列图标", "设置", "使用原生桌面图标（安全模式）", "开机启动"],
            menu.Items.Select(item => item.Label));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Create_ShowDesktopIconsCheckStateFollowsNativeDesktopVisibility(
        bool hideNativeDesktopIcons,
        bool expectedChecked)
    {
        var item = DesktopMenuModel.Create(
                hideNativeDesktopIcons,
                startWithWindows: false,
                autoArrangeDesktopIcons: true)
            .Items.Single(item => item.Kind == DesktopMenuItemKind.ToggleNativeDesktopIcons);

        Assert.Equal(expectedChecked, item.IsChecked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_StartWithWindowsCheckStateFollowsConfig(bool startWithWindows)
    {
        var item = DesktopMenuModel.Create(
                hideNativeDesktopIcons: true,
                startWithWindows,
                autoArrangeDesktopIcons: true)
            .Items.Single(item => item.Kind == DesktopMenuItemKind.ToggleStartWithWindows);

        Assert.Equal(startWithWindows, item.IsChecked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_AutoArrangeCheckStateFollowsConfig(bool autoArrange)
    {
        var item = DesktopMenuModel.Create(
                hideNativeDesktopIcons: true,
                startWithWindows: false,
                autoArrangeDesktopIcons: autoArrange)
            .Items.Single(item => item.Kind == DesktopMenuItemKind.ToggleAutoArrangeDesktopIcons);

        Assert.Equal(autoArrange, item.IsChecked);
    }
}
