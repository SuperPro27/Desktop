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
        Assert.Contains("图标显示", labels);
        Assert.Contains("排序方式", labels);
        Assert.Contains("新建分区", labels);
    }
}
