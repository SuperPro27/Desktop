using System.Collections.Concurrent;
using System.Drawing;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Converters;

public sealed class PathIconConverter : IValueConverter
{
    private static readonly ShellIconService IconService = new();
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return Cache.GetOrAdd(path, CreateImageSource);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    private static ImageSource? CreateImageSource(string path)
    {
        using var icon = IconService.TryExtractIcon(path, 128);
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
}
