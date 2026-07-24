namespace DesktopBeautifier.Services;

public enum DesktopMenuItemKind
{
    NewFence,
    RefreshDesktop,
    ToggleAutoArrangeDesktopIcons,
    Settings,
    ToggleNativeDesktopIcons,
    ToggleStartWithWindows
}

public sealed record DesktopMenuItemModel(DesktopMenuItemKind Kind, string Label, bool IsChecked = false);

public sealed record DesktopMenuModel(IReadOnlyList<DesktopMenuItemModel> Items)
{
    public static DesktopMenuModel Create(
        bool hideNativeDesktopIcons,
        bool startWithWindows,
        bool autoArrangeDesktopIcons)
    {
        return new DesktopMenuModel(
        [
            new DesktopMenuItemModel(DesktopMenuItemKind.NewFence, "新建分区"),
            new DesktopMenuItemModel(DesktopMenuItemKind.RefreshDesktop, "刷新桌面"),
            new DesktopMenuItemModel(
                DesktopMenuItemKind.ToggleAutoArrangeDesktopIcons,
                "自动排列图标",
                autoArrangeDesktopIcons),
            new DesktopMenuItemModel(DesktopMenuItemKind.Settings, "设置"),
            new DesktopMenuItemModel(DesktopMenuItemKind.ToggleNativeDesktopIcons, "使用原生桌面图标（安全模式）", !hideNativeDesktopIcons),
            new DesktopMenuItemModel(DesktopMenuItemKind.ToggleStartWithWindows, "开机启动", startWithWindows)
        ]);
    }
}
