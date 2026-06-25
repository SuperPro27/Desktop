using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopKeyboardCapturePolicyTests
{
    [Theory]
    [InlineData(true, true, false, DesktopKeyboardCommand.Rename, true)]
    [InlineData(true, false, true, DesktopKeyboardCommand.Cancel, true)]
    [InlineData(true, false, false, DesktopKeyboardCommand.Paste, true)]
    [InlineData(false, true, false, DesktopKeyboardCommand.Rename, false)]
    [InlineData(false, false, true, DesktopKeyboardCommand.Cancel, false)]
    [InlineData(false, false, false, DesktopKeyboardCommand.Paste, false)]
    [InlineData(true, true, false, DesktopKeyboardCommand.None, false)]
    public void ShouldHandleCommand_OnlyHandlesMappedCommandsDuringDesktopInteraction(
        bool hasDesktopSession,
        bool hasSelection,
        bool isMenuOpen,
        DesktopKeyboardCommand command,
        bool expected)
    {
        var shouldHandle = DesktopKeyboardCapturePolicy.ShouldHandleCommand(
            hasDesktopSession,
            hasSelection,
            isMenuOpen,
            command);

        Assert.Equal(expected, shouldHandle);
    }
}
