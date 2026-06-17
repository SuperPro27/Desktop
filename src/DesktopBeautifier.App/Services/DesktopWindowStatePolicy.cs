using System.Windows;

namespace DesktopBeautifier.Services;

public static class DesktopWindowStatePolicy
{
    public static bool ShouldRestore(WindowState state)
    {
        return state == WindowState.Minimized;
    }
}
