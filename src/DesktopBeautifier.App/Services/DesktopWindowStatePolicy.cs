using System.Windows;

namespace DesktopBeautifier.Services;

public static class DesktopWindowStatePolicy
{
    private static readonly TimeSpan ShowDesktopRecoveryDelay = TimeSpan.FromMilliseconds(200);

    public static bool ShouldRestore(WindowState state)
    {
        return state == WindowState.Minimized;
    }

    public static TimeSpan GetShowDesktopRecoveryDelay()
    {
        return ShowDesktopRecoveryDelay;
    }
}
