namespace DesktopBeautifier.Services;

public static class FenceInteractionPolicy
{
    public static bool ShouldCloseFenceMenuForGlobalMouseDown(bool isMenuOpen, bool isPointerInsideMenu)
    {
        return isMenuOpen && !isPointerInsideMenu;
    }

    public static bool ShouldEndKeyboardSessionForGlobalMouseDown(bool isPointerInsideMainWindow)
    {
        return !isPointerInsideMainWindow;
    }

    public static bool ShouldEndKeyboardSessionOnWindowDeactivated()
    {
        return true;
    }

    public static bool ShouldUseGlobalHooksForFenceMenu()
    {
        return false;
    }

    public static bool ShouldCloseFenceMenuOnWindowDeactivated()
    {
        return true;
    }

    public static bool ShouldSuspendDesktopKeyboardHooksForFenceMenu()
    {
        return true;
    }

    public static bool ShouldKeepKeyboardHookForFenceMenu()
    {
        return true;
    }
}
