namespace DesktopBeautifier.Services;

public static class DesktopKeyboardCapturePolicy
{
    public static bool ShouldHandleCommand(
        bool hasDesktopSession,
        bool hasSelection,
        bool isMenuOpen,
        DesktopKeyboardCommand command)
    {
        return command != DesktopKeyboardCommand.None && hasDesktopSession && (hasSelection || isMenuOpen || command == DesktopKeyboardCommand.Paste);
    }
}
