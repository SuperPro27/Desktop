using System.Diagnostics;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopIconCrashRecoveryLauncherTests
{
    [Fact]
    public void Start_CreatesHiddenRecoveryProcessForCurrentExecutable()
    {
        ProcessStartInfo? captured = null;
        var launcher = new DesktopIconCrashRecoveryLauncher(
            () => "C:/app/DesktopBeautifier.exe",
            info =>
            {
                captured = info;
                return true;
            });

        var started = launcher.Start(ownerProcessId: 777, statePath: "C:/state path/desktop-icons-hidden.state");

        Assert.True(started);
        Assert.NotNull(captured);
        Assert.Equal("C:/app/DesktopBeautifier.exe", captured.FileName);
        Assert.Equal("--restore-desktop-icons-when-owner-exits 777 \"C:/state path/desktop-icons-hidden.state\"", captured.Arguments);
        Assert.False(captured.UseShellExecute);
        Assert.True(captured.CreateNoWindow);
    }

    [Fact]
    public void Start_ReturnsFalseWhenExecutablePathIsMissing()
    {
        var launcher = new DesktopIconCrashRecoveryLauncher(
            () => string.Empty,
            _ => true);

        var started = launcher.Start(ownerProcessId: 777, statePath: "C:/state/file.state");

        Assert.False(started);
    }
}
