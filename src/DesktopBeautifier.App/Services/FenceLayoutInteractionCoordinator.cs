namespace DesktopBeautifier.Services;

public sealed record FenceLayoutInteractionCompletion(
    bool WasActive,
    bool NativeSyncPending,
    DesktopLayout? StableTopology);

public sealed class FenceLayoutInteractionCoordinator
{
    private DesktopLayout? _pendingStableTopology;
    private bool _nativeSyncPending;

    public bool IsActive { get; private set; }

    public bool Begin()
    {
        if (IsActive)
        {
            return false;
        }

        IsActive = true;
        _pendingStableTopology = null;
        _nativeSyncPending = false;
        return true;
    }

    public bool DeferNativeSync()
    {
        if (!IsActive)
        {
            return false;
        }

        _nativeSyncPending = true;
        return true;
    }

    public bool DeferStableTopology(DesktopLayout layout)
    {
        if (!IsActive)
        {
            return false;
        }

        _pendingStableTopology = layout;
        return true;
    }

    public FenceLayoutInteractionCompletion Complete()
    {
        if (!IsActive)
        {
            return new FenceLayoutInteractionCompletion(false, false, null);
        }

        var completion = new FenceLayoutInteractionCompletion(
            true,
            _nativeSyncPending,
            _pendingStableTopology);
        IsActive = false;
        _nativeSyncPending = false;
        _pendingStableTopology = null;
        return completion;
    }
}
