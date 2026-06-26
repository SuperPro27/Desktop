namespace DesktopBeautifier.Services;

public static class DesktopKeyboardCapturePolicy
{
    public static bool ShouldHandleCommand(
        bool hasDesktopSession,
        bool hasSelection,
        bool isMenuOpen,
        DesktopKeyboardCommand command)
    {
        if (command == DesktopKeyboardCommand.None)
        {
            return false;
        }

        if (isMenuOpen && command == DesktopKeyboardCommand.Cancel)
        {
            return true;
        }

        return hasDesktopSession && (hasSelection || isMenuOpen || command == DesktopKeyboardCommand.Paste);
    }
}
