using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuModelTests
{
    [Fact]
    public void Create_ReturnsFenceMenuItems()
    {
        var model = FenceMenuModel.Create();

        Assert.Collection(
            model.Items.Select(item => item.Label),
            label => Assert.Equal("重命名", label),
            label => Assert.Equal("图标显示", label),
            label => Assert.Equal("排序方式", label),
            label => Assert.Equal("新建分区", label),
            label => Assert.Equal("删除分区", label));
    }

    [Fact]
    public void Create_ReturnsIconAndSortSubItems()
    {
        var model = FenceMenuModel.Create();

        Assert.Equal(
            ["小图标", "中图标", "大图标", "显示名称"],
            model.Items.Single(item => item.Kind == FenceMenuItemKind.IconDisplay).Children.Select(item => item.Label));
        Assert.Equal(
            ["手动排序", "按名称", "按类型", "按修改时间"],
            model.Items.Single(item => item.Kind == FenceMenuItemKind.SortMode).Children.Select(item => item.Label));
    }
}
