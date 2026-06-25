using System.Windows.Input;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopKeyboardShortcutsTests
{
    [Theory]
    [InlineData(Key.F2, ModifierKeys.None, DesktopKeyboardCommand.Rename)]
    [InlineData(Key.Delete, ModifierKeys.None, DesktopKeyboardCommand.Delete)]
    [InlineData(Key.C, ModifierKeys.Control, DesktopKeyboardCommand.Copy)]
    [InlineData(Key.X, ModifierKeys.Control, DesktopKeyboardCommand.Cut)]
    [InlineData(Key.V, ModifierKeys.Control, DesktopKeyboardCommand.Paste)]
    [InlineData(Key.Escape, ModifierKeys.None, DesktopKeyboardCommand.Cancel)]
    [InlineData(Key.Return, ModifierKeys.None, DesktopKeyboardCommand.Open)]
    public void FromKey_ReturnsDesktopCommand(Key key, ModifierKeys modifiers, DesktopKeyboardCommand expected)
    {
        var command = DesktopKeyboardShortcuts.FromKey(key, modifiers);

        Assert.Equal(expected, command);
    }

    [Fact]
    public void FromKey_IgnoresUnmappedKey()
    {
        var command = DesktopKeyboardShortcuts.FromKey(Key.A, ModifierKeys.None);

        Assert.Equal(DesktopKeyboardCommand.None, command);
    }
}
