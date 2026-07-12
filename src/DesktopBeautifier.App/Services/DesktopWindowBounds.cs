using System.Windows;

namespace DesktopBeautifier.Services;

public readonly record struct DesktopWindowBounds(
    double Left,
    double Top,
    double Width,
    double Height,
    double DeviceScale = 1)
{
    public static DesktopWindowBounds FromWorkArea(Rect workArea)
    {
        return new DesktopWindowBounds(workArea.Left, workArea.Top, workArea.Width, workArea.Height);
    }

    public static DesktopWindowBounds FromLayout(DesktopLayout layout)
    {
        return new DesktopWindowBounds(
            layout.VirtualBounds.X,
            layout.VirtualBounds.Y,
            layout.VirtualBounds.Width,
            layout.VirtualBounds.Height,
            layout.RootDpiScale);
    }
}
