using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopBeautifier.Services;

public static class IconImageNormalizer
{
    private const byte AlphaThreshold = 8;
    private const double MaxUpscale = 2.5;

    public static BitmapSource Normalize(BitmapSource source, int canvasPixels)
    {
        var formatted = ToBgra32(source);
        var sourceStride = formatted.PixelWidth * 4;
        var sourcePixels = new byte[sourceStride * formatted.PixelHeight];
        formatted.CopyPixels(sourcePixels, sourceStride, 0);

        var bounds = FindAlphaBounds(sourcePixels, formatted.PixelWidth, formatted.PixelHeight);
        if (bounds is null)
        {
            return CreateTransparent(canvasPixels);
        }

        var maxContentPixels = Math.Max(1, canvasPixels - 16);
        var fitScale = Math.Min(
            maxContentPixels / (double)bounds.Value.Width,
            maxContentPixels / (double)bounds.Value.Height);
        var scale = fitScale > 1 ? Math.Min(fitScale, MaxUpscale) : fitScale;
        var targetWidth = Math.Max(1, (int)Math.Round(bounds.Value.Width * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(bounds.Value.Height * scale));
        var offsetX = (canvasPixels - targetWidth) / 2;
        var offsetY = (canvasPixels - targetHeight) / 2;

        var targetStride = canvasPixels * 4;
        var targetPixels = new byte[targetStride * canvasPixels];

        for (var y = 0; y < targetHeight; y++)
        {
            for (var x = 0; x < targetWidth; x++)
            {
                var sourceX = bounds.Value.X + Math.Min(bounds.Value.Width - 1, (int)(x / scale));
                var sourceY = bounds.Value.Y + Math.Min(bounds.Value.Height - 1, (int)(y / scale));
                var sourceOffset = (sourceY * formatted.PixelWidth + sourceX) * 4;
                var targetOffset = ((offsetY + y) * canvasPixels + offsetX + x) * 4;

                targetPixels[targetOffset] = sourcePixels[sourceOffset];
                targetPixels[targetOffset + 1] = sourcePixels[sourceOffset + 1];
                targetPixels[targetOffset + 2] = sourcePixels[sourceOffset + 2];
                targetPixels[targetOffset + 3] = sourcePixels[sourceOffset + 3];
            }
        }

        var normalized = BitmapSource.Create(
            canvasPixels,
            canvasPixels,
            source.DpiX,
            source.DpiY,
            PixelFormats.Bgra32,
            null,
            targetPixels,
            targetStride);
        normalized.Freeze();
        return normalized;
    }

    private static BitmapSource ToBgra32(BitmapSource source)
    {
        if (source.Format == PixelFormats.Bgra32)
        {
            return source;
        }

        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        converted.Freeze();
        return converted;
    }

    private static Int32Rect? FindAlphaBounds(byte[] pixels, int width, int height)
    {
        var minX = width;
        var minY = height;
        var maxX = -1;
        var maxY = -1;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var alpha = pixels[(y * width + x) * 4 + 3];
                if (alpha <= AlphaThreshold)
                {
                    continue;
                }

                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        return maxX < 0 ? null : new Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private static BitmapSource CreateTransparent(int canvasPixels)
    {
        var stride = canvasPixels * 4;
        var pixels = new byte[stride * canvasPixels];
        var transparent = BitmapSource.Create(
            canvasPixels,
            canvasPixels,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            stride);
        transparent.Freeze();
        return transparent;
    }
}
