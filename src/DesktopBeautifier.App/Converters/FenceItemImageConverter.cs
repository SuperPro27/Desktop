using System.Globalization;
using System.IO;
using System.Collections.Concurrent;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Converters;

public sealed class FenceItemImageConverter : IMultiValueConverter
{
    private static readonly ConcurrentDictionary<string, ImageSource?> CoverCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentQueue<string> CoverCacheOrder = new();
    public const int CoverCacheCapacity = 128;

    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var coverImagePath = values.Length > 0 ? values[0] as string : null;
        var itemPath = values.Length > 1 ? values[1] as string : null;
        var viewMode = values.Length > 2 ? values[2] as string : null;
        return ResolveImageSource(coverImagePath, itemPath, viewMode);
    }

    public static ImageSource? ResolveImageSource(
        string? coverImagePath,
        string? itemPath,
        string? viewMode,
        int desiredPixels = 128)
    {
        if (!string.IsNullOrWhiteSpace(coverImagePath) && File.Exists(coverImagePath))
        {
            var cover = GetOrLoadCover(coverImagePath);
            if (cover is not null)
            {
                return cover;
            }
        }

        if (!string.IsNullOrWhiteSpace(itemPath) &&
            SteamLibraryArtworkService.ResolveArtworkPath(itemPath, viewMode) is { } steamArtworkPath)
        {
            var steamArtwork = GetOrLoadCover(steamArtworkPath);
            if (steamArtwork is not null)
            {
                return steamArtwork;
            }
        }

        return PathIconConverter.LoadImageSource(itemPath ?? string.Empty, desiredPixels);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    private static ImageSource? LoadBitmap(string path)
    {
        try
        {
            var decodeWidth = GetDecodeWidth(path);
            var image = new BitmapImage();
            using var stream = File.OpenRead(path);
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (decodeWidth > 512)
            {
                image.DecodePixelWidth = 512;
            }
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (IOException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static int GetDecodeWidth(string path)
    {
        using var stream = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.DelayCreation,
            BitmapCacheOption.None);
        return decoder.Frames.Count > 0 ? decoder.Frames[0].PixelWidth : 0;
    }

    private static ImageSource? GetOrLoadCover(string path)
    {
        if (CoverCache.TryGetValue(path, out var cached))
        {
            return cached;
        }

        var created = LoadBitmap(path);
        CoverCache[path] = created;
        CoverCacheOrder.Enqueue(path);
        while (CoverCache.Count > CoverCacheCapacity && CoverCacheOrder.TryDequeue(out var oldest))
        {
            CoverCache.TryRemove(oldest, out _);
        }

        return created;
    }
}
