using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopBeautifier.Services;

public static class IconImageNormalizer
{
    private const byte AlphaThreshold = 8;
    private const double MaxUpscale = 2.5;
    private const int EdgePadding = 2;

    public static BitmapSource Normalize(BitmapSource source, int canvasPixels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(canvasPixels, 1);

        var formatted = ToBgra32(source);
        var sourceStride = formatted.PixelWidth * 4;
        var sourcePixels = new byte[sourceStride * formatted.PixelHeight];
        formatted.CopyPixels(sourcePixels, sourceStride, 0);

        var visibleBounds = FindAlphaBounds(sourcePixels, formatted.PixelWidth, formatted.PixelHeight);
        if (visibleBounds is null)
        {
            return CreateTransparent(canvasPixels);
        }

        var maxContentPixels = Math.Max(1, canvasPixels - 16);
        var fitScale = Math.Min(
            maxContentPixels / (double)visibleBounds.Value.Width,
            maxContentPixels / (double)visibleBounds.Value.Height);
        var scale = fitScale > 1 ? Math.Min(fitScale, MaxUpscale) : fitScale;
        var cropBounds = AddPadding(
            visibleBounds.Value,
            formatted.PixelWidth,
            formatted.PixelHeight);
        var visibleTargetWidth = visibleBounds.Value.Width * scale;
        var visibleTargetHeight = visibleBounds.Value.Height * scale;
        var offsetX = (canvasPixels - visibleTargetWidth) / 2d -
            (visibleBounds.Value.X - cropBounds.X) * scale;
        var offsetY = (canvasPixels - visibleTargetHeight) / 2d -
            (visibleBounds.Value.Y - cropBounds.Y) * scale;

        var cropped = new CroppedBitmap(formatted, cropBounds);
        cropped.Freeze();
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.Fant);
        using (var drawingContext = visual.RenderOpen())
        {
            drawingContext.DrawImage(
                cropped,
                new Rect(offsetX, offsetY, cropBounds.Width * scale, cropBounds.Height * scale));
        }

        var normalized = new RenderTargetBitmap(
            canvasPixels,
            canvasPixels,
            96,
            96,
            PixelFormats.Pbgra32);
        normalized.Render(visual);
        normalized.Freeze();
        return normalized;
    }

    private static Int32Rect AddPadding(Int32Rect bounds, int width, int height)
    {
        var left = Math.Max(0, bounds.X - EdgePadding);
        var top = Math.Max(0, bounds.Y - EdgePadding);
        var right = Math.Min(width, bounds.X + bounds.Width + EdgePadding);
        var bottom = Math.Min(height, bounds.Y + bounds.Height + EdgePadding);
        return new Int32Rect(left, top, right - left, bottom - top);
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
            PixelFormats.Pbgra32,
            null,
            pixels,
            stride);
        transparent.Freeze();
        return transparent;
    }
}
