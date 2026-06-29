using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopDropTargetTests
{
    [Fact]
    public void ShouldHandle_ReturnsTrueForFenceItemDroppedOutsideFence()
    {
        var item = new FenceItemConfig
        {
            Id = "item",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var data = FenceDragData.CreateFenceItemData(item, "source");

        var shouldHandle = DesktopDropTarget.ShouldHandle(isInsideFenceControl: false, data);

        Assert.True(shouldHandle);
    }

    [Fact]
    public void ShouldHandle_ReturnsFalseForFenceItemDroppedInsideFence()
    {
        var item = new FenceItemConfig
        {
            Id = "item",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var data = FenceDragData.CreateFenceItemData(item, "source");

        var shouldHandle = DesktopDropTarget.ShouldHandle(isInsideFenceControl: true, data);

        Assert.False(shouldHandle);
    }

    [Fact]
    public void ShouldHandle_ReturnsTrueForVirtualDesktopItemDragOutsideFence()
    {
        var item = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var data = FenceDragData.CreateVirtualDesktopItemData(item);

        var shouldHandle = DesktopDropTarget.ShouldHandle(isInsideFenceControl: false, data);

        Assert.True(shouldHandle);
    }
}
