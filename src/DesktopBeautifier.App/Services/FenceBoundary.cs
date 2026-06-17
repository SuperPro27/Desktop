namespace DesktopBeautifier.Services;

public readonly record struct FenceBounds(double X, double Y, double Width, double Height);

public static class FenceBoundary
{
    public static FenceBounds Clamp(
        double x,
        double y,
        double width,
        double height,
        double desktopWidth,
        double desktopHeight)
    {
        var safeDesktopWidth = Math.Max(0, desktopWidth);
        var safeDesktopHeight = Math.Max(0, desktopHeight);
        var safeWidth = safeDesktopWidth > 0 ? Math.Min(width, safeDesktopWidth) : width;
        var safeHeight = safeDesktopHeight > 0 ? Math.Min(height, safeDesktopHeight) : height;
        var maxX = Math.Max(0, safeDesktopWidth - safeWidth);
        var maxY = Math.Max(0, safeDesktopHeight - safeHeight);

        return new FenceBounds(
            Math.Clamp(x, 0, maxX),
            Math.Clamp(y, 0, maxY),
            safeWidth,
            safeHeight);
    }
}
