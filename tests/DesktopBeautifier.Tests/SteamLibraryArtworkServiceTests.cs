using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SteamLibraryArtworkServiceTests
{
    [Fact]
    public void ResolveArtworkPath_WhenCoverCardAndPortraitExists_ReturnsPortrait()
    {
        var layout = CreateSteamLayout("431960");
        var portrait = Path.Combine(layout.LibraryDirectory, "library_600x900_schinese.jpg");
        var header = Path.Combine(layout.LibraryDirectory, "header_schinese.jpg");
        WriteBytes(portrait, 20_000);
        WriteBytes(header, 40_000);
        WriteSteamShortcut(layout.ShortcutPath, "431960", layout.IconPath);

        try
        {
            var artworkPath = SteamLibraryArtworkService.ResolveArtworkPath(layout.ShortcutPath, "cover-card");

            Assert.Equal(portrait, artworkPath, ignoreCase: true);
        }
        finally
        {
            Directory.Delete(layout.RootDirectory, recursive: true);
        }
    }

    [Fact]
    public void ResolveArtworkPath_WhenWideCardAndHeaderExists_ReturnsHeader()
    {
        var layout = CreateSteamLayout("431960");
        var portrait = Path.Combine(layout.LibraryDirectory, "library_600x900_schinese.jpg");
        var header = Path.Combine(layout.LibraryDirectory, "header_schinese.jpg");
        WriteBytes(portrait, 50_000);
        WriteBytes(header, 20_000);
        WriteSteamShortcut(layout.ShortcutPath, "431960", layout.IconPath);

        try
        {
            var artworkPath = SteamLibraryArtworkService.ResolveArtworkPath(layout.ShortcutPath, "wide-card");

            Assert.Equal(header, artworkPath, ignoreCase: true);
        }
        finally
        {
            Directory.Delete(layout.RootDirectory, recursive: true);
        }
    }

    [Fact]
    public void ResolveArtworkPath_WhenOnlySmallIconArtworkExists_ReturnsNull()
    {
        var layout = CreateSteamLayout("2245620");
        var iconArtwork = Path.Combine(layout.LibraryDirectory, "ef28ecacda4095ef19d92475bee6af6283ea6a6e.jpg");
        WriteBytes(iconArtwork, 1_503);
        WriteSteamShortcut(layout.ShortcutPath, "2245620", layout.IconPath);
        var cacheRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        try
        {
            var artworkPath = SteamLibraryArtworkService.ResolveArtworkPath(
                layout.ShortcutPath,
                "cover-card",
                cacheRoot,
                _ => null);

            Assert.Null(artworkPath);
        }
        finally
        {
            Directory.Delete(layout.RootDirectory, recursive: true);
            if (Directory.Exists(cacheRoot))
            {
                Directory.Delete(cacheRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ResolveArtworkPath_WhenLocalArtworkMissing_DownloadsRemoteArtworkToCache()
    {
        var layout = CreateSteamLayout("2245620");
        WriteSteamShortcut(layout.ShortcutPath, "2245620", layout.IconPath);
        var cacheRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var downloadedUrls = new List<string>();

        try
        {
            var artworkPath = SteamLibraryArtworkService.ResolveArtworkPath(
                layout.ShortcutPath,
                "cover-card",
                cacheRoot,
                uri =>
                {
                    downloadedUrls.Add(uri.ToString());
                    return uri.AbsoluteUri.EndsWith("/library_600x900.jpg", StringComparison.OrdinalIgnoreCase)
                        ? [1, 2, 3]
                        : null;
                });

            var expectedPath = Path.Combine(cacheRoot, "2245620", "library_600x900.jpg");
            Assert.Equal(expectedPath, artworkPath, ignoreCase: true);
            Assert.True(File.Exists(expectedPath));
            Assert.Contains("https://cdn.cloudflare.steamstatic.com/steam/apps/2245620/library_600x900.jpg", downloadedUrls);
        }
        finally
        {
            Directory.Delete(layout.RootDirectory, recursive: true);
            if (Directory.Exists(cacheRoot))
            {
                Directory.Delete(cacheRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ResolveArtworkPath_WhenGridMode_ReturnsNull()
    {
        var layout = CreateSteamLayout("431960");
        var portrait = Path.Combine(layout.LibraryDirectory, "library_600x900_schinese.jpg");
        WriteBytes(portrait, 20_000);
        WriteSteamShortcut(layout.ShortcutPath, "431960", layout.IconPath);

        try
        {
            var artworkPath = SteamLibraryArtworkService.ResolveArtworkPath(layout.ShortcutPath, "grid");

            Assert.Null(artworkPath);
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

    private static void WriteBytes(string path, int length)
    {
        File.WriteAllBytes(path, new byte[length]);
    }

    private sealed record SteamLayout(
        string RootDirectory,
        string LibraryDirectory,
        string IconPath,
        string ShortcutPath);
}
