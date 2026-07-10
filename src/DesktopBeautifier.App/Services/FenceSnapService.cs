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
        FenceSnapOptions? options = null,
        FenceSnapMode mode = FenceSnapMode.Move)
    {
        return AdjustWithGuides(
            requestedBounds,
            desktopWidth,
            desktopHeight,
            siblingFences,
            options,
            mode).Bounds;
    }

    public static FenceSnapResult AdjustWithGuides(
        FenceBounds requestedBounds,
        double desktopWidth,
        double desktopHeight,
        IEnumerable<FenceBounds> siblingFences,
        FenceSnapOptions? options = null,
        FenceSnapMode mode = FenceSnapMode.Move,
        FenceSnapState? state = null)
    {
        var snapOptions = options ?? new FenceSnapOptions();
        var guides = new List<SnapGuide>();
        var resized = EnsureSafeSize(requestedBounds, desktopWidth, desktopHeight, snapOptions);
        if (mode == FenceSnapMode.Resize)
        {
            return AdjustResizeWithGuides(resized, desktopWidth, desktopHeight, siblingFences, snapOptions, guides);
        }

        resized = state?.Apply(resized, guides, snapOptions) ?? resized;
        var snapped = SnapToDesktopEdges(
            resized,
            desktopWidth,
            desktopHeight,
            snapOptions.DesktopEdgeDistance,
            guides);
        snapped = SnapToSiblingEdges(
            snapped,
            siblingFences,
            snapOptions.FenceEdgeDistance,
            desktopWidth,
            desktopHeight,
            guides);
        var clamped = FenceBoundary.Clamp(snapped.X, snapped.Y, snapped.Width, snapped.Height, desktopWidth, desktopHeight);
        AddClampGuidesIfNeeded(snapped, clamped, desktopWidth, desktopHeight, guides);
        state?.Update(requestedBounds, clamped, guides);
        return new FenceSnapResult(clamped, guides);
    }

    private static FenceSnapResult AdjustResizeWithGuides(
        FenceBounds bounds,
        double desktopWidth,
        double desktopHeight,
        IEnumerable<FenceBounds> siblingFences,
        FenceSnapOptions options,
        List<SnapGuide> guides)
    {
        var width = bounds.Width;
        var height = bounds.Height;
        var right = bounds.X + width;
        var bottom = bounds.Y + height;

        if (desktopWidth > 0 && Math.Abs(right - desktopWidth) <= options.DesktopEdgeDistance)
        {
            width = Math.Max(options.MinWidth, desktopWidth - bounds.X);
            AddGuide(guides, SnapGuideOrientation.Vertical, desktopWidth, SnapGuideKind.DesktopEdge, desktopHeight);
        }

        if (desktopHeight > 0 && Math.Abs(bottom - desktopHeight) <= options.DesktopEdgeDistance)
        {
            height = Math.Max(options.MinHeight, desktopHeight - bounds.Y);
            AddGuide(guides, SnapGuideOrientation.Horizontal, desktopHeight, SnapGuideKind.DesktopEdge, desktopWidth);
        }

        foreach (var sibling in siblingFences)
        {
            var siblingLeft = sibling.X;
            var siblingRight = sibling.X + sibling.Width;
            var siblingTop = sibling.Y;
            var siblingBottom = sibling.Y + sibling.Height;
            width = SnapResizeEnd(width, bounds.X, siblingLeft, options.MinWidth, options.FenceEdgeDistance, out var xGuide)
                ?? SnapResizeEnd(width, bounds.X, siblingRight, options.MinWidth, options.FenceEdgeDistance, out xGuide)
                ?? width;
            if (xGuide is not null)
            {
                AddGuide(guides, SnapGuideOrientation.Vertical, xGuide.Value, SnapGuideKind.FenceEdge, desktopHeight);
            }

            height = SnapResizeEnd(height, bounds.Y, siblingTop, options.MinHeight, options.FenceEdgeDistance, out var yGuide)
                ?? SnapResizeEnd(height, bounds.Y, siblingBottom, options.MinHeight, options.FenceEdgeDistance, out yGuide)
                ?? height;
            if (yGuide is not null)
            {
                AddGuide(guides, SnapGuideOrientation.Horizontal, yGuide.Value, SnapGuideKind.FenceEdge, desktopWidth);
            }
        }

        var clamped = ClampResizeFromOrigin(bounds.X, bounds.Y, width, height, desktopWidth, desktopHeight, options);
        AddResizeClampGuidesIfNeeded(bounds with { Width = width, Height = height }, clamped, desktopWidth, desktopHeight, guides);
        return new FenceSnapResult(clamped, guides);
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
        double distance,
        List<SnapGuide> guides)
    {
        var x = bounds.X;
        var y = bounds.Y;
        if (Math.Abs(x) <= distance)
        {
            x = 0;
            AddGuide(guides, SnapGuideOrientation.Vertical, 0, SnapGuideKind.DesktopEdge, desktopHeight);
        }
        else if (desktopWidth > 0 && Math.Abs((x + bounds.Width) - desktopWidth) <= distance)
        {
            x = desktopWidth - bounds.Width;
            AddGuide(guides, SnapGuideOrientation.Vertical, desktopWidth, SnapGuideKind.DesktopEdge, desktopHeight);
        }

        if (Math.Abs(y) <= distance)
        {
            y = 0;
            AddGuide(guides, SnapGuideOrientation.Horizontal, 0, SnapGuideKind.DesktopEdge, desktopWidth);
        }
        else if (desktopHeight > 0 && Math.Abs((y + bounds.Height) - desktopHeight) <= distance)
        {
            y = desktopHeight - bounds.Height;
            AddGuide(guides, SnapGuideOrientation.Horizontal, desktopHeight, SnapGuideKind.DesktopEdge, desktopWidth);
        }

        return bounds with { X = x, Y = y };
    }

    private static FenceBounds SnapToSiblingEdges(
        FenceBounds bounds,
        IEnumerable<FenceBounds> siblingFences,
        double distance,
        double desktopWidth,
        double desktopHeight,
        List<SnapGuide> guides)
    {
        var xCandidate = default(SnapCandidate?);
        var yCandidate = default(SnapCandidate?);
        foreach (var sibling in siblingFences)
        {
            var siblingLeft = sibling.X;
            var siblingRight = sibling.X + sibling.Width;
            var siblingTop = sibling.Y;
            var siblingBottom = sibling.Y + sibling.Height;
            ConsiderCandidate(ref xCandidate, bounds.X, siblingLeft, siblingLeft, distance);
            ConsiderCandidate(ref xCandidate, bounds.X, siblingRight, siblingRight, distance);
            ConsiderCandidate(ref xCandidate, bounds.X, siblingLeft - bounds.Width, siblingLeft, distance);
            ConsiderCandidate(ref xCandidate, bounds.X, siblingRight - bounds.Width, siblingRight, distance);
            ConsiderCandidate(ref yCandidate, bounds.Y, siblingTop, siblingTop, distance);
            ConsiderCandidate(ref yCandidate, bounds.Y, siblingBottom, siblingBottom, distance);
            ConsiderCandidate(ref yCandidate, bounds.Y, siblingTop - bounds.Height, siblingTop, distance);
            ConsiderCandidate(ref yCandidate, bounds.Y, siblingBottom - bounds.Height, siblingBottom, distance);
        }

        var x = xCandidate?.Position ?? bounds.X;
        var y = yCandidate?.Position ?? bounds.Y;
        if (xCandidate is { } horizontal)
        {
            AddGuide(guides, SnapGuideOrientation.Vertical, horizontal.Guide, SnapGuideKind.FenceEdge, desktopHeight);
        }

        if (yCandidate is { } vertical)
        {
            AddGuide(guides, SnapGuideOrientation.Horizontal, vertical.Guide, SnapGuideKind.FenceEdge, desktopWidth);
        }

        return bounds with { X = x, Y = y };
    }

    private static void ConsiderCandidate(
        ref SnapCandidate? current,
        double requestedPosition,
        double candidatePosition,
        double guide,
        double maximumDistance)
    {
        var distance = Math.Abs(candidatePosition - requestedPosition);
        if (distance > maximumDistance)
        {
            return;
        }

        var candidate = new SnapCandidate(candidatePosition, guide, distance);
        if (current is null ||
            candidate.Distance < current.Value.Distance - 0.001 ||
            (Math.Abs(candidate.Distance - current.Value.Distance) < 0.001 && candidate.Guide < current.Value.Guide))
        {
            current = candidate;
        }
    }

    private readonly record struct SnapCandidate(double Position, double Guide, double Distance);

    private static void AddClampGuidesIfNeeded(
        FenceBounds snapped,
        FenceBounds clamped,
        double desktopWidth,
        double desktopHeight,
        List<SnapGuide> guides)
    {
        if (Math.Abs(snapped.X - clamped.X) >= 0.1)
        {
            AddGuide(
                guides,
                SnapGuideOrientation.Vertical,
                clamped.X <= 0 ? 0 : desktopWidth,
                SnapGuideKind.DesktopEdge,
                desktopHeight);
        }

        if (Math.Abs(snapped.Y - clamped.Y) >= 0.1)
        {
            AddGuide(
                guides,
                SnapGuideOrientation.Horizontal,
                clamped.Y <= 0 ? 0 : desktopHeight,
                SnapGuideKind.DesktopEdge,
                desktopWidth);
        }
    }

    private static double? SnapResizeEnd(
        double size,
        double origin,
        double target,
        double minSize,
        double distance,
        out double? guidePosition)
    {
        guidePosition = null;
        var end = origin + size;
        if (Math.Abs(end - target) > distance)
        {
            return null;
        }

        var snappedSize = target - origin;
        if (snappedSize < minSize)
        {
            return null;
        }

        guidePosition = target;
        return snappedSize;
    }

    private static FenceBounds ClampResizeFromOrigin(
        double x,
        double y,
        double width,
        double height,
        double desktopWidth,
        double desktopHeight,
        FenceSnapOptions options)
    {
        var safeX = Math.Max(0, x);
        var safeY = Math.Max(0, y);
        var maxWidth = desktopWidth > 0 ? Math.Max(options.MinWidth, desktopWidth - safeX) : width;
        var maxHeight = desktopHeight > 0 ? Math.Max(options.MinHeight, desktopHeight - safeY) : height;
        return new FenceBounds(
            safeX,
            safeY,
            Math.Min(Math.Max(options.MinWidth, width), maxWidth),
            Math.Min(Math.Max(options.MinHeight, height), maxHeight));
    }

    private static void AddResizeClampGuidesIfNeeded(
        FenceBounds requested,
        FenceBounds clamped,
        double desktopWidth,
        double desktopHeight,
        List<SnapGuide> guides)
    {
        if (Math.Abs(requested.Width - clamped.Width) >= 0.1 && desktopWidth > 0)
        {
            AddGuide(guides, SnapGuideOrientation.Vertical, desktopWidth, SnapGuideKind.DesktopEdge, desktopHeight);
        }

        if (Math.Abs(requested.Height - clamped.Height) >= 0.1 && desktopHeight > 0)
        {
            AddGuide(guides, SnapGuideOrientation.Horizontal, desktopHeight, SnapGuideKind.DesktopEdge, desktopWidth);
        }
    }

    private static void AddGuide(
        List<SnapGuide> guides,
        SnapGuideOrientation orientation,
        double position,
        SnapGuideKind kind,
        double length)
    {
        if (!guides.Any(guide =>
            guide.Orientation == orientation &&
            Math.Abs(guide.Position - position) < 0.1 &&
            guide.Kind == kind))
        {
            guides.Add(new SnapGuide(orientation, position, kind, length));
        }
    }
}

public sealed class FenceSnapState
{
    private AxisLock? _xLock;
    private AxisLock? _yLock;

    public FenceBounds Apply(FenceBounds requested, List<SnapGuide> guides, FenceSnapOptions options)
    {
        var releaseDistance = Math.Max(options.DesktopEdgeDistance, options.FenceEdgeDistance) * 1.6;
        var x = ApplyAxisLock(requested.X, _xLock, releaseDistance, guides);
        var y = ApplyAxisLock(requested.Y, _yLock, releaseDistance, guides);
        return requested with { X = x, Y = y };
    }

    public void Update(FenceBounds requested, FenceBounds snapped, IReadOnlyList<SnapGuide> guides)
    {
        _xLock = Math.Abs(requested.X - snapped.X) >= 0.1
            ? CreateLock(snapped.X, guides.FirstOrDefault(guide => guide.Orientation == SnapGuideOrientation.Vertical))
            : null;
        _yLock = Math.Abs(requested.Y - snapped.Y) >= 0.1
            ? CreateLock(snapped.Y, guides.FirstOrDefault(guide => guide.Orientation == SnapGuideOrientation.Horizontal))
            : null;
    }

    private static double ApplyAxisLock(
        double requested,
        AxisLock? axisLock,
        double releaseDistance,
        List<SnapGuide> guides)
    {
        if (axisLock is not { } active || Math.Abs(requested - active.Position) > releaseDistance)
        {
            return requested;
        }

        if (active.Guide is not null && !guides.Contains(active.Guide))
        {
            guides.Add(active.Guide);
        }

        return active.Position;
    }

    private static AxisLock CreateLock(double position, SnapGuide? guide)
    {
        return new AxisLock(position, guide);
    }

    private sealed record AxisLock(double Position, SnapGuide? Guide);
}
