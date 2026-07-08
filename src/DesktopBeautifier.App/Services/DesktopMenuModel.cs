namespace DesktopBeautifier.Services;

public enum DesktopMenuItemKind
{
    NewFence,
    RefreshDesktop,
    Settings,
    ToggleNativeDesktopIcons,
    ToggleStartWithWindows
}

public sealed record DesktopMenuItemModel(DesktopMenuItemKind Kind, string Label, bool IsChecked = false);

public sealed record DesktopMenuModel(IReadOnlyList<DesktopMenuItemModel> Items)
{
    public static DesktopMenuModel Create(bool hideNativeDesktopIcons, bool startWithWindows)
    {
        return new DesktopMenuModel(
        [
            new DesktopMenuItemModel(DesktopMenuItemKind.NewFence, "新建分区"),
            new DesktopMenuItemModel(DesktopMenuItemKind.RefreshDesktop, "刷新桌面"),
            new DesktopMenuItemModel(DesktopMenuItemKind.Settings, "设置"),
            new DesktopMenuItemModel(DesktopMenuItemKind.ToggleNativeDesktopIcons, "显示桌面图标", !hideNativeDesktopIcons),
            new DesktopMenuItemModel(DesktopMenuItemKind.ToggleStartWithWindows, "开机启动", startWithWindows)
        ]);
    }
}
