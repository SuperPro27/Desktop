namespace DesktopBeautifier.Services;

public interface IFenceMemberDragSession
{
    string SourceFenceId { get; }
    string SourceItemId { get; }
    bool WasCancelled { get; }
    void Cancel();
    bool ShouldReleaseToDesktop(bool dropWasHandled, bool isDesktopPoint, bool isInsideFence);
}

public sealed class FenceMemberDragSession(
    string sourceFenceId,
    string sourceItemId) : IFenceMemberDragSession
{
    public string SourceFenceId { get; } = sourceFenceId;
    public string SourceItemId { get; } = sourceItemId;
    public bool WasCancelled { get; private set; }

    public void Cancel()
    {
        WasCancelled = true;
    }

    public bool ShouldReleaseToDesktop(
        bool dropWasHandled,
        bool isDesktopPoint,
        bool isInsideFence)
    {
        return !dropWasHandled && !WasCancelled && isDesktopPoint && !isInsideFence;
    }
}
