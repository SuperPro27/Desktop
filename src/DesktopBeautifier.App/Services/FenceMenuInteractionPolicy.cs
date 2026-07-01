namespace DesktopBeautifier.Services;

public static class FenceMenuInteractionPolicy
{
    public static bool ShouldOpenFenceMenuForRightClick(bool isFenceItemSource)
    {
        return !isFenceItemSource;
    }

    public static bool ShouldReplayRightClickAfterOverlayClose(bool isPointerInsideMenu)
    {
        return !isPointerInsideMenu;
    }
}
