namespace DesktopBeautifier.Services;

public static class DesktopMouseInteraction
{
    public static bool ShouldOpenFromMouseDown(int clickCount)
    {
        return clickCount >= 2;
    }

    public static bool ShouldClearSelection(bool isInsideIcon, bool isInsideFence)
    {
        return !isInsideIcon && !isInsideFence;
    }
}
