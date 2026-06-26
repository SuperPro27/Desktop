namespace DesktopBeautifier.Services;

public static class FenceMenuInteractionPolicy
{
    public static bool ShouldOpenFenceMenuForRightClick(bool isFenceItemSource)
    {
        return !isFenceItemSource;
    }
}
