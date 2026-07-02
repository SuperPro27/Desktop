using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopIconCrashRecoveryCommandTests
{
    [Fact]
    public void TryParse_ParsesRestoreCommand()
    {
        var parsed = DesktopIconCrashRecoveryCommand.TryParse(
            ["--restore-desktop-icons-when-owner-exits", "1234", "C:/state/desktop-icons-hidden.state"],
            out var command);

        Assert.True(parsed);
        Assert.Equal(1234, command.OwnerProcessId);
        Assert.Equal("C:/state/desktop-icons-hidden.state", command.StatePath);
    }

    [Fact]
    public void TryParse_RejectsInvalidProcessId()
    {
        var parsed = DesktopIconCrashRecoveryCommand.TryParse(
            ["--restore-desktop-icons-when-owner-exits", "abc", "C:/state/file.state"],
            out _);

        Assert.False(parsed);
    }

    [Fact]
    public void ToArguments_QuotesStatePath()
    {
        var command = new DesktopIconCrashRecoveryCommand(42, "C:/state path/file.state");

        var arguments = command.ToArguments();

        Assert.Equal("--restore-desktop-icons-when-owner-exits 42 \"C:/state path/file.state\"", arguments);
    }
}
