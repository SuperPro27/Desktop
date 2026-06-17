using System.Windows.Media;

namespace DesktopBeautifier.Services;

public static class DesktopDragSurface
{
    private static readonly System.Windows.Media.Brush ActiveBrush = CreateActiveBrush();

    public static System.Windows.Media.Brush GetBrush(bool isInternalDragActive)
    {
        return isInternalDragActive ? ActiveBrush : System.Windows.Media.Brushes.Transparent;
    }

    private static System.Windows.Media.Brush CreateActiveBrush()
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0));
        brush.Freeze();
        return brush;
    }
}
