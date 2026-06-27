using System.IO;
using System.Net.Http;

namespace DesktopBeautifier.Services;

public static class SteamLibraryArtworkService
{
    private static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(4)
    };

    private static readonly string[] CoverCardPrefixes =
    [
        "library_600x900",
        "header",
        "library_hero"
    ];

    private static readonly string[] WideCardPrefixes =
    [
        "header",
        "library_hero",
        "library_600x900"
    ];

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".bmp"
    };

    public static string? ResolveArtworkPath(string itemPath, string? viewMode)
    {
        return ResolveArtworkPath(itemPath, viewMode, cacheRootOverride: null, downloadBytesOverride: null);
    }

    public static string? ResolveArtworkPath(
        string itemPath,
        string? viewMode,
        string? cacheRootOverride,
        Func<Uri, byte[]?>? downloadBytesOverride)
    {
        if (viewMode is not ("cover-card" or "wide-card"))
        {
            return null;
        }

        var shortcut = SteamUrlShortcut.TryRead(itemPath);
        if (shortcut is null ||
            string.IsNullOrWhiteSpace(shortcut.IconFile) ||
            ResolveSteamRoot(shortcut.IconFile) is not { } steamRoot)
        {
            return null;
        }

        var libraryDirectory = Path.Combine(steamRoot, "appcache", "librarycache", shortcut.AppId);
        var localArtworkPath = ResolveLocalArtworkPath(libraryDirectory, viewMode);
        if (localArtworkPath is not null)
        {
            return localArtworkPath;
        }

        return ResolveCachedOrDownloadArtwork(
            shortcut.AppId,
            viewMode,
            cacheRootOverride,
            downloadBytesOverride ?? DownloadBytes);
    }

    private static string? ResolveLocalArtworkPath(string libraryDirectory, string viewMode)
    {
        if (!Directory.Exists(libraryDirectory))
        {
            return null;
        }

        var prefixes = viewMode == "wide-card" ? WideCardPrefixes : CoverCardPrefixes;
        var files = Directory.EnumerateFiles(libraryDirectory, "*", SearchOption.TopDirectoryOnly)
            .Where(IsUsableImage)
            .Select(path => new FileInfo(path))
            .Where(file => file.Length > 0)
            .ToArray();

        foreach (var prefix in prefixes)
        {
            var match = files
                .Where(file => file.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(file => file.Length)
                .FirstOrDefault();
            if (match is not null)
            {
                return match.FullName;
            }
        }

        return files
            .Where(file => file.Length >= 10_000 && !IsDecorativeArtwork(file.Name))
            .OrderByDescending(file => file.Length)
            .FirstOrDefault()
            ?.FullName;
    }

    private static string? ResolveCachedOrDownloadArtwork(
        string appId,
        string viewMode,
        string? cacheRootOverride,
        Func<Uri, byte[]?> downloadBytes)
    {
        var cacheDirectory = Path.Combine(
            cacheRootOverride ?? GetDefaultCacheRoot(),
            appId);
        try
        {
            Directory.CreateDirectory(cacheDirectory);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        foreach (var fileName in GetRemoteCandidateFileNames(viewMode))
        {
            var cachePath = Path.Combine(cacheDirectory, fileName);
            if (File.Exists(cachePath) && new FileInfo(cachePath).Length > 0)
            {
                return cachePath;
            }

            var uri = new Uri($"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/{fileName}");
            var bytes = downloadBytes(uri);
            if (bytes is null || bytes.Length == 0)
            {
                continue;
            }

            try
            {
                File.WriteAllBytes(cachePath, bytes);
                return cachePath;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        return null;
    }

    private static string[] GetRemoteCandidateFileNames(string viewMode)
    {
        return viewMode == "wide-card"
            ? ["header.jpg", "library_hero.jpg", "library_600x900.jpg"]
            : ["library_600x900.jpg", "header.jpg", "library_hero.jpg"];
    }

    private static string GetDefaultCacheRoot()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "DesktopBeautifier", "steam-artwork");
    }

    private static byte[]? DownloadBytes(Uri uri)
    {
        try
        {
            using var response = HttpClient.GetAsync(uri).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException)
        {
            return null;
        }
    }

    private static string? ResolveSteamRoot(string iconFile)
    {
        try
        {
            var gamesDirectory = Directory.GetParent(iconFile);
            var steamContentDirectory = gamesDirectory?.Parent;
            var steamRoot = steamContentDirectory?.Parent;
            if (gamesDirectory is null ||
                steamContentDirectory is null ||
                steamRoot is null ||
                !gamesDirectory.Name.Equals("games", StringComparison.OrdinalIgnoreCase) ||
                !steamContentDirectory.Name.Equals("steam", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return steamRoot.FullName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool IsUsableImage(string path)
    {
        return ImageExtensions.Contains(Path.GetExtension(path)) &&
            !IsDecorativeArtwork(Path.GetFileName(path));
    }

    private static bool IsDecorativeArtwork(string fileName)
    {
        return fileName.Contains("blur", StringComparison.OrdinalIgnoreCase) ||
            fileName.StartsWith("logo", StringComparison.OrdinalIgnoreCase);
    }
}
