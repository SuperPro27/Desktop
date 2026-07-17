using System.IO;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public static class FenceDragData
{
    public const string SourceFenceIdFormat = "DesktopBeautifier.SourceFenceId";
    public const string SourceItemIdFormat = "DesktopBeautifier.SourceItemId";
    public const string SourcePathFormat = "DesktopBeautifier.SourcePath";
    public const string VirtualDesktopItemIdFormat = "DesktopBeautifier.VirtualDesktopItemId";

    public static System.Windows.DataObject CreateFenceItemData(FenceItemConfig item, string fenceId)
    {
        var shellIdentity = string.IsNullOrWhiteSpace(item.ShellIdentity) ? item.Path : item.ShellIdentity;
        var data = new System.Windows.DataObject();
        data.SetData(SourceFenceIdFormat, fenceId);
        data.SetData(SourceItemIdFormat, item.Id);
        data.SetData(SourcePathFormat, shellIdentity ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(item.Path) && Path.IsPathFullyQualified(item.Path))
        {
            data.SetData(System.Windows.DataFormats.FileDrop, new[] { item.Path });
        }
        return data;
    }

    public static System.Windows.DataObject CreateVirtualDesktopItemData(FenceItemConfig item)
    {
        var data = new System.Windows.DataObject();
        data.SetData(VirtualDesktopItemIdFormat, item.Id);
        data.SetData(SourcePathFormat, item.Path);
        return data;
    }

    public static bool HasInternalDragData(System.Windows.IDataObject data)
    {
        return data.GetDataPresent(SourcePathFormat);
    }

    public static bool TryGetInternalPath(System.Windows.IDataObject data, out string path)
    {
        path = data.GetData(SourcePathFormat) as string ?? string.Empty;
        return path.Length > 0;
    }
}
