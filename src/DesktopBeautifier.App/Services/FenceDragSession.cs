namespace DesktopBeautifier.Services;

public sealed class FenceDragSession
{
    public static readonly TimeSpan DefaultFrameInterval = TimeSpan.FromMilliseconds(15);

    private bool _hasPendingFrame;
    private TimeSpan? _lastFrameTime;

    public FenceDragSession(FenceBounds initialBounds, FenceSnapMode mode)
    {
        InitialBounds = initialBounds;
        LatestBounds = initialBounds;
        Mode = mode;
    }

    public FenceBounds InitialBounds { get; }
    public FenceBounds LatestBounds { get; private set; }
    public FenceSnapMode Mode { get; }
    public FenceSnapState SnapState { get; } = new();

    public void Update(FenceBounds requestedBounds)
    {
        LatestBounds = requestedBounds;
        _hasPendingFrame = true;
    }

    public void UpdateResizeFromPointer(
        double startX,
        double startY,
        double currentX,
        double currentY)
    {
        Update(InitialBounds with
        {
            Width = InitialBounds.Width + currentX - startX,
            Height = InitialBounds.Height + currentY - startY
        });
    }

    public bool TryTakeFrame(TimeSpan renderingTime, out FenceBounds bounds)
    {
        bounds = LatestBounds;
        if (!_hasPendingFrame ||
            (_lastFrameTime is { } last && renderingTime - last < DefaultFrameInterval))
        {
            return false;
        }

        _hasPendingFrame = false;
        _lastFrameTime = renderingTime;
        return true;
    }

    public FenceBounds Commit()
    {
        _hasPendingFrame = false;
        return LatestBounds;
    }

    public FenceBounds Cancel()
    {
        _hasPendingFrame = false;
        return InitialBounds;
    }
}
