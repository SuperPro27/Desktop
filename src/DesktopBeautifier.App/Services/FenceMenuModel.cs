namespace DesktopBeautifier.Services;

public enum FenceMenuItemKind
{
    Rename,
    IconDisplay,
    IconSmall,
    IconMedium,
    IconLarge,
    ToggleLabels,
    ViewMode,
    ViewGrid,
    ViewCompact,
    ViewCoverCard,
    ViewWideCard,
    SortMode,
    SortManual,
    SortName,
    SortType,
    SortModifiedTime,
    NewFence,
    DeleteFence
}

public sealed record FenceMenuItemModel(
    FenceMenuItemKind Kind,
    string Label,
    IReadOnlyList<FenceMenuItemModel> Children);

public sealed record FenceMenuModel(IReadOnlyList<FenceMenuItemModel> Items)
{
    public static FenceMenuModel Create()
    {
        return new FenceMenuModel(
        [
            new(FenceMenuItemKind.Rename, "重命名", []),
            new(
                FenceMenuItemKind.IconDisplay,
                "图标与名称",
                [
                    new(FenceMenuItemKind.IconSmall, "卡片小尺寸", []),
                    new(FenceMenuItemKind.IconMedium, "卡片中尺寸", []),
                    new(FenceMenuItemKind.IconLarge, "卡片大尺寸", []),
                    new(FenceMenuItemKind.ToggleLabels, "显示名称", [])
                ]),
            new(
                FenceMenuItemKind.ViewMode,
                "视图模式",
                [
                    new(FenceMenuItemKind.ViewGrid, "网格", []),
                    new(FenceMenuItemKind.ViewCompact, "紧凑", []),
                    new(FenceMenuItemKind.ViewCoverCard, "封面卡片", []),
                    new(FenceMenuItemKind.ViewWideCard, "横向卡片", [])
                ]),
            new(
                FenceMenuItemKind.SortMode,
                "排序方式",
                [
                    new(FenceMenuItemKind.SortManual, "手动排序", []),
                    new(FenceMenuItemKind.SortName, "按名称", []),
                    new(FenceMenuItemKind.SortType, "按类型", []),
                    new(FenceMenuItemKind.SortModifiedTime, "按修改时间", [])
                ]),
            new(FenceMenuItemKind.NewFence, "新建分区", [])
        ]);
    }
}
