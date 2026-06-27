using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopBeautifier.Converters;
using DrawingColor = System.Drawing.Color;

namespace DesktopBeautifier.Tests;

public sealed class PathIconConverterTests
{
    [Fact]
    public void Convert_WhenSteamUrlIconFileChanges_RefreshesCachedIcon()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var redIconPath = Path.Combine(directory, "red.ico");
        var blueIconPath = Path.Combine(directory, "blue.ico");
        var shortcutPath = Path.Combine(directory, "Steam Game.url");
        CreateSolidColorIcon(redIconPath, DrawingColor.Red);
        CreateSolidColorIcon(blueIconPath, DrawingColor.Blue);
        WriteSteamShortcut(shortcutPath, redIconPath);
        var converter = new PathIconConverter();

        try
        {
            var red = Assert.IsAssignableFrom<ImageSource>(
                converter.Convert(shortcutPath, typeof(object), null!, CultureInfo.InvariantCulture));

            WriteSteamShortcut(shortcutPath, blueIconPath);
            var blue = Assert.IsAssignableFrom<ImageSource>(
                converter.Convert(shortcutPath, typeof(object), null!, CultureInfo.InvariantCulture));

            AssertDominantColor(red, red: true);
            AssertDominantColor(blue, red: false);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void WriteSteamShortcut(string shortcutPath, string iconPath)
    {
        File.WriteAllText(shortcutPath, $"""
        [InternetShortcut]
        URL=steam://rungameid/431960
        IconFile={iconPath}
        IconIndex=0
        """);
    }

    private static void AssertDominantColor(ImageSource source, bool red)
    {
        var bitmap = Assert.IsAssignableFrom<BitmapSource>(source);
        var formatted = bitmap.Format == PixelFormats.Bgra32
            ? bitmap
            : new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var stride = formatted.PixelWidth * 4;
        var pixels = new byte[stride * formatted.PixelHeight];
        formatted.CopyPixels(pixels, stride, 0);

        long redTotal = 0;
        long blueTotal = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            blueTotal += pixels[i];
            redTotal += pixels[i + 2];
        }

        if (red)
        {
            Assert.True(redTotal > blueTotal * 2, $"Expected red icon, red={redTotal}, blue={blueTotal}.");
        }
        else
        {
            Assert.True(blueTotal > redTotal * 2, $"Expected blue icon, red={redTotal}, blue={blueTotal}.");
        }
    }

    private static void CreateSolidColorIcon(string iconPath, DrawingColor color)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(color);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            using var stream = File.Create(iconPath);
            icon.Save(stream);
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr iconHandle);
}
