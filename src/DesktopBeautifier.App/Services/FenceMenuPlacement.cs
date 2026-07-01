namespace DesktopBeautifier.Services;

public readonly record struct FenceMenuPlacement(double X, double Y)
{
    public const double Margin = 8;

    public static FenceMenuPlacement Clamp(
        double requestedX,
        double requestedY,
        double menuWidth,
        double menuHeight,
        double surfaceWidth,
        double surfaceHeight)
    {
        return Clamp(
            requestedX,
            requestedY,
            menuWidth,
            menuHeight,
            new FenceBounds(0, 0, surfaceWidth, surfaceHeight));
    }

    public static FenceMenuPlacement Clamp(
        double requestedX,
        double requestedY,
        double menuWidth,
        double menuHeight,
        FenceBounds monitorBounds)
    {
        var minX = monitorBounds.X + Margin;
        var minY = monitorBounds.Y + Margin;
        var maxX = Math.Max(minX, monitorBounds.X + monitorBounds.Width - menuWidth - Margin);
        var maxY = Math.Max(minY, monitorBounds.Y + monitorBounds.Height - menuHeight - Margin);
        return new FenceMenuPlacement(
            Math.Clamp(requestedX, minX, maxX),
            Math.Clamp(requestedY, minY, maxY));
    }
}
