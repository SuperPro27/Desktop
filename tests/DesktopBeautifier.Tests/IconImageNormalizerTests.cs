using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class IconImageNormalizerTests
{
    [Fact]
    public void Normalize_CentersOpaqueContentFromTopLeftCanvas()
    {
        var source = CreateSource(128, 128, new Int32Rect(0, 0, 32, 32));

        var normalized = IconImageNormalizer.Normalize(source, 128);
        var bounds = GetAlphaBounds(normalized);

        Assert.NotNull(bounds);
        Assert.True(bounds.Value.X >= 20, $"Expected centered X >= 20, got {bounds.Value.X}.");
        Assert.True(bounds.Value.Y >= 20, $"Expected centered Y >= 20, got {bounds.Value.Y}.");
        Assert.True(bounds.Value.Width >= 72, $"Expected content to be reasonably visible, got {bounds.Value.Width}.");
    }

    [Fact]
    public void Normalize_DoesNotOverScaleLowResolutionContent()
    {
        var source = CreateSource(128, 128, new Int32Rect(0, 0, 16, 16));

        var normalized = IconImageNormalizer.Normalize(source, 128);
        var bounds = GetAlphaBounds(normalized);

        Assert.NotNull(bounds);
        Assert.True(bounds.Value.Width <= 44, $"Expected low-res icon to stay modest, got {bounds.Value.Width}.");
        Assert.True(bounds.Value.X >= 40, $"Expected low-res icon to be centered, got {bounds.Value.X}.");
    }

    private static BitmapSource CreateSource(int width, int height, Int32Rect opaqueRect)
    {
        var pixels = new byte[width * height * 4];
        for (var y = opaqueRect.Y; y < opaqueRect.Y + opaqueRect.Height; y++)
        {
            for (var x = opaqueRect.X; x < opaqueRect.X + opaqueRect.Width; x++)
            {
                var offset = (y * width + x) * 4;
                pixels[offset] = 0;
                pixels[offset + 1] = 0;
                pixels[offset + 2] = 255;
                pixels[offset + 3] = 255;
            }
        }

        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        source.Freeze();
        return source;
    }

    private static Int32Rect? GetAlphaBounds(BitmapSource source)
    {
        var formatted = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var stride = formatted.PixelWidth * 4;
        var pixels = new byte[stride * formatted.PixelHeight];
        formatted.CopyPixels(pixels, stride, 0);

        var minX = formatted.PixelWidth;
        var minY = formatted.PixelHeight;
        var maxX = -1;
        var maxY = -1;

        for (var y = 0; y < formatted.PixelHeight; y++)
        {
            for (var x = 0; x < formatted.PixelWidth; x++)
            {
                var alpha = pixels[(y * formatted.PixelWidth + x) * 4 + 3];
                if (alpha == 0)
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
}
