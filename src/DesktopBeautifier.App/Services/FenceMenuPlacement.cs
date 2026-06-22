namespace DesktopBeautifier.Services;

public readonly record struct FenceMenuPosition(double X, double Y);

public static class FenceMenuPlacement
{
    private const double EdgeMargin = 8;

    public static FenceMenuPosition Clamp(
        double desiredX,
        double desiredY,
        double menuWidth,
        double menuHeight,
        double desktopWidth,
        double desktopHeight)
    {
        var maxX = Math.Max(EdgeMargin, desktopWidth - menuWidth - EdgeMargin);
        var maxY = Math.Max(EdgeMargin, desktopHeight - menuHeight - EdgeMargin);
        return new FenceMenuPosition(
            Math.Clamp(desiredX, EdgeMargin, maxX),
            Math.Clamp(desiredY, EdgeMargin, maxY));
    }
}
