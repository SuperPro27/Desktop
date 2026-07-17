namespace DesktopBeautifier.Services;

public sealed class FenceDragSession
{
    public static readonly TimeSpan DefaultFrameInterval = TimeSpan.FromMilliseconds(15);

    private bool _hasPendingFrame;
    private TimeSpan? _lastFrameTime;
    private readonly double _initialPointerX;
    private readonly double _initialPointerY;
    private FenceDragCompletion _completion;

    public FenceDragSession(
        FenceBounds initialBounds,
        FenceSnapMode mode,
        double initialPointerX = 0,
        double initialPointerY = 0)
    {
        InitialBounds = initialBounds;
        LatestBounds = initialBounds;
        Mode = mode;
        _initialPointerX = initialPointerX;
        _initialPointerY = initialPointerY;
    }

    public FenceBounds InitialBounds { get; }
    public FenceBounds LatestBounds { get; private set; }
    public FenceSnapMode Mode { get; }
    public FenceSnapState SnapState { get; } = new();
    public bool IsCompleted => _completion is not FenceDragCompletion.Active;

    public void UpdateFromPointer(double pointerX, double pointerY)
    {
        if (IsCompleted)
        {
            return;
        }

        var deltaX = pointerX - _initialPointerX;
        var deltaY = pointerY - _initialPointerY;
        Update(Mode == FenceSnapMode.Resize
            ? InitialBounds with
            {
                Width = InitialBounds.Width + deltaX,
                Height = InitialBounds.Height + deltaY
            }
            : InitialBounds with
            {
                X = InitialBounds.X + deltaX,
                Y = InitialBounds.Y + deltaY
            });
    }

    public void Update(FenceBounds requestedBounds)
    {
        if (IsCompleted)
        {
            return;
        }

        LatestBounds = requestedBounds;
        _hasPendingFrame = true;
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
        if (_completion is FenceDragCompletion.Canceled)
        {
            return InitialBounds;
        }

        _completion = FenceDragCompletion.Committed;
        return LatestBounds;
    }

    public FenceBounds Cancel()
    {
        _hasPendingFrame = false;
        if (_completion is FenceDragCompletion.Committed)
        {
            return LatestBounds;
        }

        _completion = FenceDragCompletion.Canceled;
        return InitialBounds;
    }

    private enum FenceDragCompletion
    {
        Active,
        Committed,
        Canceled
    }
}
