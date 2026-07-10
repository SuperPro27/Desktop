using DesktopBeautifier.Services;
using System.Drawing;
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
    public async Task TryExtractIcon_WhenCalledConcurrently_DoesNotReleaseSharedImageListEarly()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "concurrent icon test");
        var service = new ShellIconService();

        try
        {
            var widths = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
            {
                using var icon = service.TryExtractIcon(path, 64);
                return icon?.Width;
            })));

            Assert.All(widths, width => Assert.True(width >= 64));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TryExtractIcon_WhenIcoPathRequested_ReturnsIcoContent()
    {
        var iconPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.ico");
        CreateSolidColorIcon(iconPath, Color.Red);
        var service = new ShellIconService();

        try
        {
            using var icon = service.TryExtractIcon(iconPath, 128);

            Assert.NotNull(icon);
            using var bitmap = icon.ToBitmap();
            var sample = bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2);
            Assert.True(sample.R > 200, $"Expected red icon content, got {sample}.");
            Assert.True(sample.G < 80, $"Expected red icon content, got {sample}.");
            Assert.True(sample.B < 80, $"Expected red icon content, got {sample}.");
        }
        finally
        {
            File.Delete(iconPath);
        }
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

    [Fact]
    public void ResolveIconSourcePath_WhenSteamUrlHasExistingIconFile_ReturnsIconFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var iconPath = Path.Combine(directory, "steam-game.ico");
        var shortcutPath = Path.Combine(directory, "Steam Game.url");
        File.WriteAllText(iconPath, "icon");
        File.WriteAllText(shortcutPath, $"""
        [InternetShortcut]
        URL=steam://rungameid/431960
        IconFile={iconPath}
        IconIndex=0
        """);
        var service = new ShellIconService();

        try
        {
            var iconSourcePath = service.ResolveIconSourcePath(shortcutPath);

            Assert.Equal(iconPath, iconSourcePath, ignoreCase: true);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ResolveIconSourcePath_WhenSteamUrlIconFileIsMissing_ReturnsOriginalUrl()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var shortcutPath = Path.Combine(directory, "Steam Game.url");
        File.WriteAllText(shortcutPath, """
        [InternetShortcut]
        URL=steam://rungameid/431960
        IconFile=C:\missing\steam-game.ico
        IconIndex=0
        """);
        var service = new ShellIconService();

        try
        {
            var iconSourcePath = service.ResolveIconSourcePath(shortcutPath);

            Assert.Equal(shortcutPath, iconSourcePath, ignoreCase: true);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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

    private static void CreateSolidColorIcon(string iconPath, Color color)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(color);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            using var stream = File.Create(iconPath);
            icon.Save(stream);
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr iconHandle);
}
