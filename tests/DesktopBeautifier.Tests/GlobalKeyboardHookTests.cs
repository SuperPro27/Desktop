using System.Windows.Input;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class GlobalKeyboardHookTests
{
    [Theory]
    [InlineData(Key.F2, ModifierKeys.None, true)]
    [InlineData(Key.Delete, ModifierKeys.None, true)]
    [InlineData(Key.C, ModifierKeys.Control, true)]
    [InlineData(Key.X, ModifierKeys.Control, true)]
    [InlineData(Key.V, ModifierKeys.Control, true)]
    [InlineData(Key.Escape, ModifierKeys.None, true)]
    [InlineData(Key.Return, ModifierKeys.None, true)]
    [InlineData(Key.A, ModifierKeys.None, false)]
    [InlineData(Key.C, ModifierKeys.None, false)]
    [InlineData(Key.Space, ModifierKeys.None, false)]
    public void ShouldForwardToUi_OnlyForDesktopShortcutKeys(
        Key key,
        ModifierKeys modifiers,
        bool expected)
    {
        var shouldForward = GlobalKeyboardHook.ShouldForwardToUi(key, modifiers);

        Assert.Equal(expected, shouldForward);
    }
}
