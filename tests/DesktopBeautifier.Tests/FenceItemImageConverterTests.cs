using System.Globalization;
using System.Windows.Media.Imaging;
using DesktopBeautifier.Converters;

namespace DesktopBeautifier.Tests;

public sealed class FenceItemImageConverterTests
{
    [Fact]
    public void Convert_WhenCoverImageExists_UsesCoverImage()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII="));

        try
        {
            var converter = new FenceItemImageConverter();

            var result = converter.Convert([path, "C:/missing.lnk"], typeof(object), new object(), CultureInfo.InvariantCulture);

            Assert.NotNull(result);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Convert_WhenCoverImageMissing_FallsBackToItemPath()
    {
        var converter = new FenceItemImageConverter();

        var result = converter.Convert(["C:/missing-cover.png", string.Empty], typeof(object), new object(), CultureInfo.InvariantCulture);

        Assert.Null(result);
    }

    [Fact]
    public void Convert_WhenCoverImageIsBroken_FallsBackToItemPath()
    {
        var coverPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        var itemPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(coverPath, "not an image");
        File.WriteAllText(itemPath, "desktop item");

        try
        {
            var converter = new FenceItemImageConverter();

            var result = converter.Convert([coverPath, itemPath], typeof(object), new object(), CultureInfo.InvariantCulture);

            Assert.NotNull(result);
        }
        finally
        {
            File.Delete(coverPath);
            File.Delete(itemPath);
        }
    }

    [Fact]
    public void Convert_WhenSteamArtworkExistsInCardMode_UsesSteamArtwork()
    {
        var layout = CreateSteamLayout("431960");
        var artworkPath = Path.Combine(layout.LibraryDirectory, "library_600x900_schinese.jpg");
        File.WriteAllBytes(artworkPath, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII="));
        WriteSteamShortcut(layout.ShortcutPath, "431960", layout.IconPath);

        try
        {
            var converter = new FenceItemImageConverter();

            var result = converter.Convert([string.Empty, layout.ShortcutPath, "cover-card"], typeof(object), new object(), CultureInfo.InvariantCulture);

            var bitmap = Assert.IsAssignableFrom<BitmapSource>(result);
            Assert.Equal(1, bitmap.PixelWidth);
            Assert.Equal(1, bitmap.PixelHeight);
        }
        finally
        {
            Directory.Delete(layout.RootDirectory, recursive: true);
        }
    }

    private static SteamLayout CreateSteamLayout(string appId)
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var steamRoot = Path.Combine(root, "Steam");
        var gamesDirectory = Path.Combine(steamRoot, "steam", "games");
        var libraryDirectory = Path.Combine(steamRoot, "appcache", "librarycache", appId);
        Directory.CreateDirectory(gamesDirectory);
        Directory.CreateDirectory(libraryDirectory);
        var iconPath = Path.Combine(gamesDirectory, "game.ico");
        File.WriteAllText(iconPath, "icon");
        var shortcutPath = Path.Combine(root, "Game.url");
        return new SteamLayout(root, libraryDirectory, iconPath, shortcutPath);
    }

    private static void WriteSteamShortcut(string shortcutPath, string appId, string iconPath)
    {
        File.WriteAllText(shortcutPath, $"""
        [InternetShortcut]
        URL=steam://rungameid/{appId}
        IconFile={iconPath}
        IconIndex=0
        """);
    }

    private sealed record SteamLayout(
        string RootDirectory,
        string LibraryDirectory,
        string IconPath,
        string ShortcutPath);
}
