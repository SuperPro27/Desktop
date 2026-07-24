using System.Runtime.InteropServices.ComTypes;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ShellDragDropServiceTests
{
    [Fact]
    public void PrivateFormats_KeepVirtualDesktopInternalDragIdentity()
    {
        Assert.Contains(FenceDragData.VirtualDesktopItemIdFormat, ShellDragDropService.PrivateFormatNames);
        Assert.Contains(FenceDragData.SourcePathFormat, ShellDragDropService.PrivateFormatNames);

        var item = new FenceItemConfig
        {
            Id = "item-1",
            Path = @"C:\Temp\readme.txt"
        };
        var inner = FenceDragData.CreateVirtualDesktopItemData(item);

        Assert.IsAssignableFrom<IDataObject>(inner);
        Assert.Equal("item-1", inner.GetData(FenceDragData.VirtualDesktopItemIdFormat));
        Assert.Equal(item.Path, inner.GetData(FenceDragData.SourcePathFormat));
    }
}
