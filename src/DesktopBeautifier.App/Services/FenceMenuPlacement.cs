namespace DesktopBeautifier.Services;

public readonly record struct FenceMenuPlacement(double X, double Y)
{
    private const double Margin = 8;

    public static FenceMenuPlacement Clamp(
        double requestedX,
        double requestedY,
        double menuWidth,
        double menuHeight,
        double surfaceWidth,
        double surfaceHeight)
    {
        var maxX = Math.Max(Margin, surfaceWidth - menuWidth - Margin);
        var maxY = Math.Max(Margin, surfaceHeight - menuHeight - Margin);
        return new FenceMenuPlacement(
            Math.Clamp(requestedX, Margin, maxX),
            Math.Clamp(requestedY, Margin, maxY));
    }
}
