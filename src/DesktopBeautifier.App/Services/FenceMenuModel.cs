namespace DesktopBeautifier.Services;

public sealed class FenceMenuModel
{
    private FenceMenuModel(IReadOnlyList<FenceMenuItemModel> items)
    {
        Items = items;
    }

    public IReadOnlyList<FenceMenuItemModel> Items { get; }

    public static FenceMenuModel Create()
    {
        return new FenceMenuModel(
        [
            new(FenceMenuItemKind.Rename, "重命名"),
            new(
                FenceMenuItemKind.IconDisplay,
                "图标显示",
                [
                    new(FenceMenuItemKind.IconSmall, "小图标"),
                    new(FenceMenuItemKind.IconMedium, "中图标"),
                    new(FenceMenuItemKind.IconLarge, "大图标"),
                    new(FenceMenuItemKind.ToggleLabels, "显示名称")
                ]),
            new(
                FenceMenuItemKind.SortMode,
                "排序方式",
                [
                    new(FenceMenuItemKind.SortManual, "手动排序"),
                    new(FenceMenuItemKind.SortName, "按名称"),
                    new(FenceMenuItemKind.SortType, "按类型"),
                    new(FenceMenuItemKind.SortModifiedTime, "按修改时间")
                ]),
            new(FenceMenuItemKind.NewFence, "新建分区"),
            new(FenceMenuItemKind.DeleteFence, "删除分区")
        ]);
    }
}

public sealed record FenceMenuItemModel(
    FenceMenuItemKind Kind,
    string Label,
    IReadOnlyList<FenceMenuItemModel>? Children = null)
{
    public IReadOnlyList<FenceMenuItemModel> Children { get; } = Children ?? [];
}

public enum FenceMenuItemKind
{
    Rename,
    IconDisplay,
    IconSmall,
    IconMedium,
    IconLarge,
    ToggleLabels,
    SortMode,
    SortManual,
    SortName,
    SortType,
    SortModifiedTime,
    NewFence,
    DeleteFence
}
