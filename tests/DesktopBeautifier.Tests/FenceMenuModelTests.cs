using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuModelTests
{
    [Fact]
    public void Create_DefaultFenceMenuDoesNotIncludeDeleteFence()
    {
        var menu = FenceMenuModel.Create();

        Assert.Contains(menu.Items, item => item.Kind == FenceMenuItemKind.Rename);
        Assert.Contains(menu.Items, item => item.Kind == FenceMenuItemKind.IconDisplay);
        Assert.Contains(menu.Items, item => item.Kind == FenceMenuItemKind.ViewMode);
        Assert.Contains(menu.Items, item => item.Kind == FenceMenuItemKind.SortMode);
        Assert.Contains(menu.Items, item => item.Kind == FenceMenuItemKind.NewFence);
        Assert.DoesNotContain(menu.Items, item => item.Kind == FenceMenuItemKind.DeleteFence);
    }

    [Fact]
    public void Create_UsesChineseLabels()
    {
        var labels = FenceMenuModel.Create()
            .Items
            .Select(item => item.Label)
            .ToArray();

        Assert.Contains("重命名", labels);
        Assert.Contains("图标与名称", labels);
        Assert.Contains("视图模式", labels);
        Assert.Contains("排序方式", labels);
        Assert.Contains("新建分区", labels);
    }

    [Fact]
    public void Create_ViewModeMenuContainsFourDisplayModes()
    {
        var viewMode = FenceMenuModel.Create()
            .Items
            .Single(item => item.Kind == FenceMenuItemKind.ViewMode);

        Assert.Contains(viewMode.Children, item => item.Kind == FenceMenuItemKind.ViewGrid && item.Label == "网格");
        Assert.Contains(viewMode.Children, item => item.Kind == FenceMenuItemKind.ViewCompact && item.Label == "紧凑");
        Assert.Contains(viewMode.Children, item => item.Kind == FenceMenuItemKind.ViewCoverCard && item.Label == "封面卡片");
        Assert.Contains(viewMode.Children, item => item.Kind == FenceMenuItemKind.ViewWideCard && item.Label == "横向卡片");
    }
}
