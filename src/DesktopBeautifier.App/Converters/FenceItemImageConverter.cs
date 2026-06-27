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
    private static readonly PathIconConverter IconConverter = new();
    private static readonly ConcurrentDictionary<string, ImageSource?> CoverCache = new(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var coverImagePath = values.Length > 0 ? values[0] as string : null;
        if (!string.IsNullOrWhiteSpace(coverImagePath) && File.Exists(coverImagePath))
        {
            var cover = CoverCache.GetOrAdd(coverImagePath, LoadBitmap);
            if (cover is not null)
            {
                return cover;
            }
        }

        var itemPath = values.Length > 1 ? values[1] as string : null;
        var viewMode = values.Length > 2 ? values[2] as string : null;
        if (!string.IsNullOrWhiteSpace(itemPath) &&
            SteamLibraryArtworkService.ResolveArtworkPath(itemPath, viewMode) is { } steamArtworkPath)
        {
            var steamArtwork = CoverCache.GetOrAdd(steamArtworkPath, LoadBitmap);
            if (steamArtwork is not null)
            {
                return steamArtwork;
            }
        }

        return IconConverter.Convert(itemPath ?? string.Empty, targetType, parameter, culture);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    private static ImageSource? LoadBitmap(string path)
    {
        try
        {
            var image = new BitmapImage();
            using var stream = File.OpenRead(path);
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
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
}
