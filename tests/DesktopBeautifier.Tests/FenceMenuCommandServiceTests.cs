using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuCommandServiceTests
{
    [Fact]
    public void GetLabel_AddsCheckMarkForCurrentFenceState()
    {
        var fence = new FenceViewModel(new FenceConfig
        {
            IconSize = "large",
            ShowLabels = true,
            ViewMode = "wide-card",
            SortMode = "type"
        });
        var iconItem = new FenceMenuItemModel(FenceMenuItemKind.IconLarge, "大图标", []);
        var labelItem = new FenceMenuItemModel(FenceMenuItemKind.ToggleLabels, "显示名称", []);
        var viewItem = new FenceMenuItemModel(FenceMenuItemKind.ViewWideCard, "横向卡片", []);
        var sortItem = new FenceMenuItemModel(FenceMenuItemKind.SortType, "按类型", []);

        Assert.Equal("✓ 大图标", FenceMenuCommandService.GetLabel(iconItem, fence));
        Assert.Equal("✓ 显示名称", FenceMenuCommandService.GetLabel(labelItem, fence));
        Assert.Equal("✓ 横向卡片", FenceMenuCommandService.GetLabel(viewItem, fence));
        Assert.Equal("✓ 按类型", FenceMenuCommandService.GetLabel(sortItem, fence));
    }

    [Fact]
    public void GetLabel_AddsIndentForUncheckedState()
    {
        var fence = new FenceViewModel(new FenceConfig { IconSize = "medium" });
        var item = new FenceMenuItemModel(FenceMenuItemKind.IconLarge, "大图标", []);

        var label = FenceMenuCommandService.GetLabel(item, fence);

        Assert.Equal("   大图标", label);
    }

    [Theory]
    [InlineData(FenceMenuItemKind.IconSmall, "small", "grid", "manual", true)]
    [InlineData(FenceMenuItemKind.IconMedium, "medium", "grid", "manual", true)]
    [InlineData(FenceMenuItemKind.IconLarge, "large", "grid", "manual", true)]
    [InlineData(FenceMenuItemKind.ViewCompact, "medium", "compact", "manual", true)]
    [InlineData(FenceMenuItemKind.ViewCoverCard, "medium", "cover-card", "manual", true)]
    [InlineData(FenceMenuItemKind.ViewWideCard, "medium", "wide-card", "manual", true)]
    [InlineData(FenceMenuItemKind.SortName, "medium", "grid", "name", true)]
    [InlineData(FenceMenuItemKind.SortType, "medium", "grid", "type", true)]
    [InlineData(FenceMenuItemKind.SortModifiedTime, "medium", "grid", "modifiedTime", true)]
    [InlineData(FenceMenuItemKind.Rename, "medium", "grid", "manual", false)]
    public void TryApply_UpdatesSupportedFenceMenuCommands(
        FenceMenuItemKind kind,
        string iconSize,
        string viewMode,
        string sortMode,
        bool expectedHandled)
    {
        var fence = new FenceViewModel(new FenceConfig());

        var handled = FenceMenuCommandService.TryApply(kind, fence);

        Assert.Equal(expectedHandled, handled);
        Assert.Equal(iconSize, fence.IconSize);
        Assert.Equal(viewMode, fence.ViewMode);
        Assert.Equal(sortMode, fence.SortMode);
    }

    [Fact]
    public void TryApply_ToggleLabels_TogglesFenceLabelVisibility()
    {
        var fence = new FenceViewModel(new FenceConfig { ShowLabels = true });

        var handled = FenceMenuCommandService.TryApply(FenceMenuItemKind.ToggleLabels, fence);

        Assert.True(handled);
        Assert.False(fence.ShowLabels);
    }
}
