namespace DesktopBeautifier.Services;

public static class FenceMenuWarmupPolicy
{
    public static bool ShouldWarmUp(int fenceCount, bool hasWarmed)
    {
        return fenceCount > 0 && !hasWarmed;
    }
}
