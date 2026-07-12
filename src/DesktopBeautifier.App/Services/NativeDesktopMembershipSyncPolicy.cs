namespace DesktopBeautifier.Services;

public static class NativeDesktopMembershipSyncPolicy
{
    public static bool ShouldSynchronize(
        bool isLayoutMode,
        bool isFenceChromePoint)
    {
        return !isLayoutMode && !isFenceChromePoint;
    }
}
