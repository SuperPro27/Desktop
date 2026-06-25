namespace DesktopBeautifier.Services;

public static class FenceMenuDismissal
{
    public static bool ShouldDismissForGlobalMouseDown(bool isMenuVisible, bool isPointInsideMenu)
    {
        return isMenuVisible && !isPointInsideMenu;
    }
}
