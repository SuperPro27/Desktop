using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceDragDataTests
{
    [Fact]
    public void CreateFenceItemData_ExposesOriginalFileToExternalDropTargets()
    {
        var item = new FenceItemConfig
        {
            Id = "item",
            Path = "C:/Users/name/Desktop/Madoka.url",
            DisplayName = "Madoka",
            Kind = "file"
        };

        var data = FenceDragData.CreateFenceItemData(item, "source");

        Assert.True(data.GetDataPresent(System.Windows.DataFormats.FileDrop));
        Assert.Equal(
            item.Path,
            Assert.Single((string[])data.GetData(System.Windows.DataFormats.FileDrop)!));
        Assert.True(data.GetDataPresent(FenceDragData.SourceFenceIdFormat));
        Assert.True(data.GetDataPresent(FenceDragData.SourceItemIdFormat));
        Assert.True(FenceDragData.TryGetInternalPath(data, out var path));
        Assert.Equal("C:/Users/name/Desktop/Madoka.url", path);
    }

    [Fact]
    public void CreateVirtualDesktopItemData_DoesNotExposeFileDrop()
    {
        var item = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };

        var data = FenceDragData.CreateVirtualDesktopItemData(item);

        Assert.False(data.GetDataPresent(System.Windows.DataFormats.FileDrop));
        Assert.True(data.GetDataPresent(FenceDragData.VirtualDesktopItemIdFormat));
        Assert.True(FenceDragData.TryGetInternalPath(data, out var path));
        Assert.Equal("C:/Users/name/Desktop/Fork.lnk", path);
    }
}
