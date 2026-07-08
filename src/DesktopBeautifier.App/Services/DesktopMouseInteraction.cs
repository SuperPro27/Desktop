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

    public static bool ShouldClearSelection(
        bool isInsideIcon,
        bool isInsideFence,
        bool isInsideMenu,
        bool isDragging)
    {
        return !isInsideIcon &&
            !isInsideFence &&
            !isInsideMenu &&
            !isDragging;
    }

    public static bool ShouldClearSelectionFromMouseDown(
        bool isInsideIcon,
        bool isInsideFence,
        bool isFenceContentBlank,
        bool isInsideMenu,
        bool isDragging)
    {
        if (isInsideIcon || isInsideMenu || isDragging)
        {
            return false;
        }

        return !isInsideFence || isFenceContentBlank;
    }

    public static bool ShouldStartKeyboardSession(bool isInsideMenu)
    {
        return !isInsideMenu;
    }

    public static bool ShouldOpenDesktopMenu(
        bool isInsideIcon,
        bool isInsideFence,
        bool isInsideMenu,
        bool isDragging)
    {
        return !isInsideIcon &&
            !isInsideFence &&
            !isInsideMenu &&
            !isDragging;
    }
}
