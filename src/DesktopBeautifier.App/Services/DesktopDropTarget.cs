using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using DesktopBeautifier.Views;

namespace DesktopBeautifier.Services;

public static class DesktopDropTarget
{
    public static bool ShouldHandle(bool isInsideFenceControl, System.Windows.IDataObject data)
    {
        if (isInsideFenceControl)
        {
            return false;
        }

        return data.GetDataPresent(FenceDragData.VirtualDesktopItemIdFormat) ||
            (data.GetDataPresent(FenceDragData.SourceFenceIdFormat) &&
                data.GetDataPresent(FenceDragData.SourceItemIdFormat));
    }

    public static bool ShouldHandle(object? originalSource, System.Windows.IDataObject data)
    {
        return ShouldHandle(IsInsideFenceControl(originalSource as DependencyObject), data);
    }

    private static bool IsInsideFenceControl(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is FenceControl)
            {
                return true;
            }

            source = GetParent(source);
        }

        return false;
    }

    private static DependencyObject? GetParent(DependencyObject source)
    {
        if (source is FrameworkElement { Parent: DependencyObject logicalParent })
        {
            return logicalParent;
        }

        return source is Visual or Visual3D ? VisualTreeHelper.GetParent(source) : null;
    }
}
