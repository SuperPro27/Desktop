namespace DesktopBeautifier.Services;

public sealed record FenceSnapOptions(
    double DesktopEdgeDistance = 12,
    double FenceEdgeDistance = 10,
    double MinWidth = 220,
    double MinHeight = 120);

public static class FenceSnapService
{
    public static FenceBounds Adjust(
        FenceBounds requestedBounds,
        double desktopWidth,
        double desktopHeight,
        IEnumerable<FenceBounds> siblingFences,
        FenceSnapOptions? options = null)
    {
        var snapOptions = options ?? new FenceSnapOptions();
        var resized = EnsureSafeSize(requestedBounds, desktopWidth, desktopHeight, snapOptions);
        var snapped = SnapToDesktopEdges(resized, desktopWidth, desktopHeight, snapOptions.DesktopEdgeDistance);
        snapped = SnapToSiblingEdges(snapped, siblingFences, snapOptions.FenceEdgeDistance);
        return FenceBoundary.Clamp(snapped.X, snapped.Y, snapped.Width, snapped.Height, desktopWidth, desktopHeight);
    }

    private static FenceBounds EnsureSafeSize(
        FenceBounds bounds,
        double desktopWidth,
        double desktopHeight,
        FenceSnapOptions options)
    {
        var width = Math.Max(options.MinWidth, bounds.Width);
        var height = Math.Max(options.MinHeight, bounds.Height);
        if (desktopWidth > 0)
        {
            width = Math.Min(width, desktopWidth);
        }

        if (desktopHeight > 0)
        {
            height = Math.Min(height, desktopHeight);
        }

        return bounds with { Width = width, Height = height };
    }

    private static FenceBounds SnapToDesktopEdges(
        FenceBounds bounds,
        double desktopWidth,
        double desktopHeight,
        double distance)
    {
        var x = bounds.X;
        var y = bounds.Y;
        if (Math.Abs(x) <= distance)
        {
            x = 0;
        }
        else if (desktopWidth > 0 && Math.Abs((x + bounds.Width) - desktopWidth) <= distance)
        {
            x = desktopWidth - bounds.Width;
        }

        if (Math.Abs(y) <= distance)
        {
            y = 0;
        }
        else if (desktopHeight > 0 && Math.Abs((y + bounds.Height) - desktopHeight) <= distance)
        {
            y = desktopHeight - bounds.Height;
        }

        return bounds with { X = x, Y = y };
    }

    private static FenceBounds SnapToSiblingEdges(
        FenceBounds bounds,
        IEnumerable<FenceBounds> siblingFences,
        double distance)
    {
        var x = bounds.X;
        var y = bounds.Y;
        foreach (var sibling in siblingFences)
        {
            var siblingLeft = sibling.X;
            var siblingRight = sibling.X + sibling.Width;
            var siblingTop = sibling.Y;
            var siblingBottom = sibling.Y + sibling.Height;

            x = SnapAxis(x, bounds.Width, siblingLeft, siblingRight, distance);
            y = SnapAxis(y, bounds.Height, siblingTop, siblingBottom, distance);
        }

        return bounds with { X = x, Y = y };
    }

    private static double SnapAxis(
        double position,
        double size,
        double siblingStart,
        double siblingEnd,
        double distance)
    {
        var end = position + size;
        if (Math.Abs(position - siblingStart) <= distance)
        {
            return siblingStart;
        }

        if (Math.Abs(position - siblingEnd) <= distance)
        {
            return siblingEnd;
        }

        if (Math.Abs(end - siblingStart) <= distance)
        {
            return siblingStart - size;
        }

        if (Math.Abs(end - siblingEnd) <= distance)
        {
            return siblingEnd - size;
        }

        return position;
    }
}
