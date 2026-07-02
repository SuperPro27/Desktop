using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Services;

public static class FenceMenuCommandService
{
    public static string GetLabel(FenceMenuItemModel item, FenceViewModel? fence)
    {
        if (fence is null)
        {
            return item.Label;
        }

        return IsChecked(item.Kind, fence) ? $"✓ {item.Label}" : $"   {item.Label}";
    }

    public static bool TryApply(FenceMenuItemKind kind, FenceViewModel fence)
    {
        switch (kind)
        {
            case FenceMenuItemKind.IconSmall:
                fence.SetIconSize("small");
                return true;
            case FenceMenuItemKind.IconMedium:
                fence.SetIconSize("medium");
                return true;
            case FenceMenuItemKind.IconLarge:
                fence.SetIconSize("large");
                return true;
            case FenceMenuItemKind.ToggleLabels:
                fence.ToggleShowLabels();
                return true;
            case FenceMenuItemKind.ViewGrid:
                fence.SetViewMode("grid");
                return true;
            case FenceMenuItemKind.ViewCompact:
                fence.SetViewMode("compact");
                return true;
            case FenceMenuItemKind.ViewCoverCard:
                fence.SetViewMode("cover-card");
                return true;
            case FenceMenuItemKind.ViewWideCard:
                fence.SetViewMode("wide-card");
                return true;
            case FenceMenuItemKind.SortManual:
                fence.SetSortMode("manual");
                return true;
            case FenceMenuItemKind.SortName:
                fence.SetSortMode("name");
                return true;
            case FenceMenuItemKind.SortType:
                fence.SetSortMode("type");
                return true;
            case FenceMenuItemKind.SortModifiedTime:
                fence.SetSortMode("modifiedTime");
                return true;
            default:
                return false;
        }
    }

    private static bool IsChecked(FenceMenuItemKind kind, FenceViewModel fence)
    {
        return kind switch
        {
            FenceMenuItemKind.IconSmall => fence.IconSize == "small",
            FenceMenuItemKind.IconMedium => fence.IconSize == "medium",
            FenceMenuItemKind.IconLarge => fence.IconSize == "large",
            FenceMenuItemKind.ToggleLabels => fence.ShowLabels,
            FenceMenuItemKind.ViewGrid => fence.ViewMode == "grid",
            FenceMenuItemKind.ViewCompact => fence.ViewMode == "compact",
            FenceMenuItemKind.ViewCoverCard => fence.ViewMode == "cover-card",
            FenceMenuItemKind.ViewWideCard => fence.ViewMode == "wide-card",
            FenceMenuItemKind.SortManual => fence.SortMode == "manual",
            FenceMenuItemKind.SortName => fence.SortMode == "name",
            FenceMenuItemKind.SortType => fence.SortMode == "type",
            FenceMenuItemKind.SortModifiedTime => fence.SortMode == "modifiedTime",
            _ => false
        };
    }
}
