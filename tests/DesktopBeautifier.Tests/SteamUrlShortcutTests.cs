using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SteamUrlShortcutTests
{
    [Fact]
    public void TryRead_WhenSteamShortcutHasIconFile_ReturnsAppIdAndIconPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var iconPath = Path.Combine(directory, "game.ico");
        var shortcutPath = Path.Combine(directory, "Game.url");
        File.WriteAllText(iconPath, "icon");
        File.WriteAllText(shortcutPath, $"""
        [InternetShortcut]
        URL=steam://rungameid/431960
        IconFile={iconPath}
        IconIndex=0
        """);

        try
        {
            var parsed = SteamUrlShortcut.TryRead(shortcutPath);

            Assert.NotNull(parsed);
            Assert.Equal("431960", parsed.AppId);
            Assert.Equal(iconPath, parsed.IconFile, ignoreCase: true);
            Assert.Equal(0, parsed.IconIndex);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void TryRead_WhenUrlIsNotSteamGame_ReturnsNull()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var shortcutPath = Path.Combine(directory, "Website.url");
        File.WriteAllText(shortcutPath, """
        [InternetShortcut]
        URL=https://example.com
        IconFile=C:\icons\site.ico
        """);

        try
        {
            Assert.Null(SteamUrlShortcut.TryRead(shortcutPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void TryRead_WhenIconFileMissing_ReturnsShortcutWithoutIconFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var shortcutPath = Path.Combine(directory, "Game.url");
        File.WriteAllText(shortcutPath, """
        [InternetShortcut]
        URL=steam://rungameid/431960
        """);

        try
        {
            var parsed = SteamUrlShortcut.TryRead(shortcutPath);

            Assert.NotNull(parsed);
            Assert.Equal("431960", parsed.AppId);
            Assert.Null(parsed.IconFile);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void TryRead_TrimsQuotesAndAllowsUrlQuery()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var iconPath = Path.Combine(directory, "quoted game.ico");
        var shortcutPath = Path.Combine(directory, "Game.url");
        File.WriteAllText(iconPath, "icon");
        File.WriteAllText(shortcutPath, $"""
        [InternetShortcut]
          url = "steam://rungameid/431960?shortcut=1"
          iconfile = "{iconPath}"
          iconindex = 3
        """);

        try
        {
            var parsed = SteamUrlShortcut.TryRead(shortcutPath);

            Assert.NotNull(parsed);
            Assert.Equal("431960", parsed.AppId);
            Assert.Equal(iconPath, parsed.IconFile, ignoreCase: true);
            Assert.Equal(3, parsed.IconIndex);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
