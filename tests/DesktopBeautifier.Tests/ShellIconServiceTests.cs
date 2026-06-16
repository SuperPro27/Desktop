using DesktopBeautifier.Services;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DesktopBeautifier.Tests;

public sealed class ShellIconServiceTests
{
    [Fact]
    public void TryExtractIcon_WhenPathExists_ReturnsIcon()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "icon test");
        var service = new ShellIconService();

        using var icon = service.TryExtractIcon(path);

        Assert.NotNull(icon);
    }

    [Fact]
    public void TryExtractIcon_WhenLargeSizeRequested_ReturnsLargeIcon()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "icon test");
        var service = new ShellIconService();

        using var icon = service.TryExtractIcon(path, 64);

        Assert.NotNull(icon);
        Assert.True(icon.Width >= 64, $"Expected icon width >= 64, got {icon.Width}.");
        Assert.True(icon.Height >= 64, $"Expected icon height >= 64, got {icon.Height}.");
    }

    [Fact]
    public void ResolveIconSourcePath_WhenShortcutTargetsFile_ReturnsTargetPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var targetPath = Path.Combine(directory, "target.txt");
        var shortcutPath = Path.Combine(directory, "target.lnk");
        File.WriteAllText(targetPath, "shortcut target");
        CreateShortcut(shortcutPath, targetPath);
        var service = new ShellIconService();

        var iconSourcePath = service.ResolveIconSourcePath(shortcutPath);

        Assert.Equal(targetPath, iconSourcePath, ignoreCase: true);
    }

    private static void CreateShortcut(string shortcutPath, string targetPath)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell 不可用，无法创建测试快捷方式。");
        var shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("无法创建 WScript.Shell 实例。");
        object? shortcut = null;

        try
        {
            shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                binder: null,
                target: shell,
                args: [shortcutPath]);
            var shortcutType = shortcut!.GetType();
            shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [targetPath]);
            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
        finally
        {
            if (shortcut is not null)
            {
                Marshal.FinalReleaseComObject(shortcut);
            }

            Marshal.FinalReleaseComObject(shell);
        }
    }
}
