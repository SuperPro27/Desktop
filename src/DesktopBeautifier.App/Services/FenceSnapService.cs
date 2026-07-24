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
            resized = state?.ApplyResize(resized, guides, snapOptions) ?? resized;
            var result = AdjustResizeWithGuides(
                resized,
                desktopWidth,
                desktopHeight,
                siblingFences,
                snapOptions,
                guides);
            state?.UpdateResize(requestedBounds, result.Bounds, result.Guides);
            return result;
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
        ResizeSnapCandidate? widthCandidate = null;
        ResizeSnapCandidate? heightCandidate = null;
        var requestedRight = bounds.X + bounds.Width;
        var requestedBottom = bounds.Y + bounds.Height;

        if (desktopWidth > 0)
        {
            ConsiderResizeCandidate(
                ref widthCandidate,
                requestedRight,
                bounds.X,
                desktopWidth,
                options.MinWidth,
                options.DesktopEdgeDistance,
                SnapGuideKind.DesktopEdge);
        }

        if (desktopHeight > 0)
        {
            ConsiderResizeCandidate(
                ref heightCandidate,
                requestedBottom,
                bounds.Y,
                desktopHeight,
                options.MinHeight,
                options.DesktopEdgeDistance,
                SnapGuideKind.DesktopEdge);
        }

        foreach (var sibling in siblingFences)
        {
            var siblingLeft = sibling.X;
            var siblingRight = sibling.X + sibling.Width;
            var siblingTop = sibling.Y;
            var siblingBottom = sibling.Y + sibling.Height;
            ConsiderResizeCandidate(ref widthCandidate, requestedRight, bounds.X, siblingLeft, options.MinWidth, options.FenceEdgeDistance, SnapGuideKind.FenceEdge);
            ConsiderResizeCandidate(ref widthCandidate, requestedRight, bounds.X, siblingRight, options.MinWidth, options.FenceEdgeDistance, SnapGuideKind.FenceEdge);
            ConsiderResizeCandidate(ref heightCandidate, requestedBottom, bounds.Y, siblingTop, options.MinHeight, options.FenceEdgeDistance, SnapGuideKind.FenceEdge);
            ConsiderResizeCandidate(ref heightCandidate, requestedBottom, bounds.Y, siblingBottom, options.MinHeight, options.FenceEdgeDistance, SnapGuideKind.FenceEdge);
        }

        var width = widthCandidate?.Size ?? bounds.Width;
        var height = heightCandidate?.Size ?? bounds.Height;
        if (widthCandidate is { } horizontal)
        {
            AddGuide(guides, SnapGuideOrientation.Vertical, horizontal.Guide, horizontal.Kind, desktopHeight);
        }

        if (heightCandidate is { } vertical)
        {
            AddGuide(guides, SnapGuideOrientation.Horizontal, vertical.Guide, vertical.Kind, desktopWidth);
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

    private static void ConsiderResizeCandidate(
        ref ResizeSnapCandidate? current,
        double requestedEnd,
        double origin,
        double target,
        double minSize,
        double distance,
        SnapGuideKind kind)
    {
        var candidateDistance = Math.Abs(requestedEnd - target);
        var size = target - origin;
        if (candidateDistance > distance || size < minSize)
        {
            return;
        }

        var candidate = new ResizeSnapCandidate(size, target, candidateDistance, kind);
        if (current is null ||
            candidate.Distance < current.Value.Distance - 0.001 ||
            (Math.Abs(candidate.Distance - current.Value.Distance) < 0.001 &&
             candidate.Guide < current.Value.Guide))
        {
            current = candidate;
        }
    }

    private readonly record struct ResizeSnapCandidate(
        double Size,
        double Guide,
        double Distance,
        SnapGuideKind Kind);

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

    public FenceBounds ApplyResize(FenceBounds requested, List<SnapGuide> guides, FenceSnapOptions options)
    {
        var releaseDistance = Math.Max(options.DesktopEdgeDistance, options.FenceEdgeDistance) * 1.6;
        var width = ApplyAxisLock(requested.Width, _xLock, releaseDistance, guides);
        var height = ApplyAxisLock(requested.Height, _yLock, releaseDistance, guides);
        return requested with { Width = width, Height = height };
    }

    public void UpdateResize(FenceBounds requested, FenceBounds snapped, IReadOnlyList<SnapGuide> guides)
    {
        var xGuide = guides.FirstOrDefault(guide => guide.Orientation == SnapGuideOrientation.Vertical);
        var yGuide = guides.FirstOrDefault(guide => guide.Orientation == SnapGuideOrientation.Horizontal);
        _xLock = Math.Abs(requested.Width - snapped.Width) >= 0.1 && xGuide is not null
            ? CreateLock(snapped.Width, xGuide)
            : null;
        _yLock = Math.Abs(requested.Height - snapped.Height) >= 0.1 && yGuide is not null
            ? CreateLock(snapped.Height, yGuide)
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
