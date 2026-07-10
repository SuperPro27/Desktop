using System.Collections.Concurrent;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Converters;

public sealed class PathIconConverter : IValueConverter
{
    private static readonly ShellIconService IconService = new();
    private static readonly ConcurrentDictionary<IconCacheKey, ImageSource?> Cache = new();
    private static readonly ConcurrentQueue<IconCacheKey> CacheOrder = new();
    private static readonly Lazy<ImageSource> FallbackImage = new(
        CreateFallbackImageSource,
        LazyThreadSafetyMode.ExecutionAndPublication);
    public const int CacheCapacity = 256;
    public static ImageSource FallbackImageSource => FallbackImage.Value;

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return LoadImageSource(path);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    public static ImageSource? LoadImageSource(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var cacheKey = CreateCacheKey(path);
            if (Cache.TryGetValue(cacheKey, out var cached))
            {
                return cached ?? FallbackImageSource;
            }

            var created = CreateImageSource(cacheKey);
            if (created is null)
            {
                return FallbackImageSource;
            }

            Cache[cacheKey] = created;
            CacheOrder.Enqueue(cacheKey);
            TrimCache();
            return created;
        }
        catch (Exception)
        {
            return FallbackImageSource;
        }
    }

    private static void TrimCache()
    {
        while (Cache.Count > CacheCapacity && CacheOrder.TryDequeue(out var oldest))
        {
            Cache.TryRemove(oldest, out _);
        }
    }

    private static ImageSource? CreateImageSource(IconCacheKey cacheKey)
    {
        using var icon = IconService.TryExtractIcon(cacheKey.IconSourcePath, 128);
        if (icon is null)
        {
            return null;
        }

        var source = Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle,
            System.Windows.Int32Rect.Empty,
            BitmapSizeOptions.FromWidthAndHeight(128, 128));
        return IconImageNormalizer.Normalize(source, 128);
    }

    private static ImageSource CreateFallbackImageSource()
    {
        using var icon = (Icon)SystemIcons.Application.Clone();
        var source = Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle,
            System.Windows.Int32Rect.Empty,
            BitmapSizeOptions.FromWidthAndHeight(128, 128));
        return IconImageNormalizer.Normalize(source, 128);
    }

    private static IconCacheKey CreateCacheKey(string path)
    {
        var iconSourcePath = IconService.ResolveIconSourcePath(path);
        var originalStamp = GetFileStamp(path);
        var iconStamp = string.Equals(path, iconSourcePath, StringComparison.OrdinalIgnoreCase)
            ? originalStamp
            : GetFileStamp(iconSourcePath);
        return new IconCacheKey(path, iconSourcePath, originalStamp, iconStamp);
    }

    private static FileStamp GetFileStamp(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                return FileStamp.Missing;
            }

            var info = new FileInfo(path);
            return new FileStamp(info.Exists, info.LastWriteTimeUtc.Ticks, info.Length);
        }
        catch (IOException)
        {
            return FileStamp.Missing;
        }
        catch (UnauthorizedAccessException)
        {
            return FileStamp.Missing;
        }
    }

    private sealed record IconCacheKey(
        string OriginalPath,
        string IconSourcePath,
        FileStamp OriginalStamp,
        FileStamp IconStamp);

    private readonly record struct FileStamp(bool Exists, long LastWriteTicks, long Length)
    {
        public static FileStamp Missing { get; } = new(false, 0, -1);
    }
}
