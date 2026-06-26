namespace DesktopBeautifier.Services;

public readonly record struct FenceBounds(double X, double Y, double Width, double Height);

public enum SnapGuideOrientation
{
    Vertical,
    Horizontal
}

public enum SnapGuideKind
{
    DesktopEdge,
    FenceEdge
}

public enum FenceSnapMode
{
    Move,
    Resize
}

public sealed record SnapGuide(
    SnapGuideOrientation Orientation,
    double Position,
    SnapGuideKind Kind,
    double Length = 0)
{
    public double X1 => Orientation == SnapGuideOrientation.Vertical ? Position : 0;
    public double Y1 => Orientation == SnapGuideOrientation.Vertical ? 0 : Position;
    public double X2 => Orientation == SnapGuideOrientation.Vertical ? Position : Length;
    public double Y2 => Orientation == SnapGuideOrientation.Vertical ? Length : Position;
}

public sealed record FenceSnapResult(
    FenceBounds Bounds,
    IReadOnlyList<SnapGuide> Guides);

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
