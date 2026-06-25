using System.Windows.Input;

namespace DesktopBeautifier.Services;

public enum DesktopKeyboardCommand
{
    None,
    Rename,
    Delete,
    Copy,
    Cut,
    Paste,
    Cancel,
    Open
}

public static class DesktopKeyboardShortcuts
{
    public static DesktopKeyboardCommand FromKey(Key key, ModifierKeys modifiers)
    {
        return (key, modifiers) switch
        {
            (Key.F2, ModifierKeys.None) => DesktopKeyboardCommand.Rename,
            (Key.Delete, ModifierKeys.None) => DesktopKeyboardCommand.Delete,
            (Key.C, ModifierKeys.Control) => DesktopKeyboardCommand.Copy,
            (Key.X, ModifierKeys.Control) => DesktopKeyboardCommand.Cut,
            (Key.V, ModifierKeys.Control) => DesktopKeyboardCommand.Paste,
            (Key.Escape, ModifierKeys.None) => DesktopKeyboardCommand.Cancel,
            (Key.Enter or Key.Return, ModifierKeys.None) => DesktopKeyboardCommand.Open,
            _ => DesktopKeyboardCommand.None
        };
    }
}
