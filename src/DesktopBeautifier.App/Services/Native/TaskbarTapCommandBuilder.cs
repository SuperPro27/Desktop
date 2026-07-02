using System.Globalization;

namespace DesktopBeautifier.Services.Native;

public static class TaskbarTapCommandBuilder
{
    public static string CreateTransparentCommand(ResolvedTaskbarAppearance appearance)
    {
        return appearance.Opacity >= 0.995
            ? WithTaskbarLineAndStroke("clear", appearance.ShowLine, appearance.Color, appearance.StrokeOpacity)
            : WithTaskbarLineAndStroke(
                $"solid {ToTapColor(appearance.Color, appearance.Opacity)}",
                appearance.ShowLine,
                appearance.Color,
                appearance.StrokeOpacity);
    }

    public static string CreateOpaqueCommand(ResolvedTaskbarAppearance appearance)
    {
        return WithTaskbarLineAndStroke(
            $"solid {ToTapColor(appearance.Color, appearance.Opacity)}",
            appearance.ShowLine,
            appearance.Color,
            appearance.StrokeOpacity);
    }

    public static string CreateAcrylicLiteCommand(ResolvedTaskbarAppearance appearance)
    {
        var blurRadius = Math.Clamp(appearance.BlurRadius, 0, 100);
        var luminosityOpacity = Math.Clamp(appearance.LuminosityOpacity, 0, 1);
        var strokeColor = ToStrokeTapColor(appearance.Color, appearance.StrokeOpacity);
        if (appearance.Opacity >= 0.995 || HasTransparentAlpha(appearance.Color))
        {
            return WithTaskbarLineAndStroke("clear", appearance.ShowLine, appearance.Color, appearance.StrokeOpacity);
        }

        return WithTaskbarLine(
            FormattableString.Invariant($"acrylic {ToTapColor(appearance.Color, appearance.Opacity, 1 + luminosityOpacity * 1.25)} blur {blurRadius:0} lum {luminosityOpacity:0.##} stroke {strokeColor}"),
            appearance.ShowLine);
    }

    private static string WithTaskbarLine(string command, bool showLine)
    {
        return $"{command} {(showLine ? "line" : "noline")}";
    }

    private static string WithTaskbarLineAndStroke(string command, bool showLine, string color, double strokeOpacity)
    {
        return showLine
            ? $"{command} stroke {ToStrokeTapColor(color, strokeOpacity)} line"
            : $"{command} noline";
    }

    private static string ToTapColor(string color, double opacity)
    {
        return ToTapColor(color, opacity, 1);
    }

    private static string ToTapColor(string color, double opacity, double alphaMultiplier)
    {
        var (_, red, green, blue) = ParseColor(color);
        var alpha = (byte)Math.Round(Math.Clamp(ToAlphaFromTransparency(opacity) * alphaMultiplier, 0, 1) * 255);
        return FormattableString.Invariant($"#{alpha:X2}{red:X2}{green:X2}{blue:X2}");
    }

    private static double ToAlphaFromTransparency(double transparency)
    {
        return 1 - Math.Clamp(transparency, 0, 1);
    }

    private static string ToStrokeTapColor(string color, double opacity)
    {
        var alpha = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255);
        return IsLightColor(color)
            ? FormattableString.Invariant($"#{alpha:X2}000000")
            : FormattableString.Invariant($"#{alpha:X2}FFFFFF");
    }

    private static bool IsLightColor(string color)
    {
        var (_, red, green, blue) = ParseColor(color);
        var luminance = (0.2126 * red + 0.7152 * green + 0.0722 * blue) / 255;
        return luminance >= 0.58;
    }

    private static bool HasTransparentAlpha(string color)
    {
        var (alpha, _, _, _) = ParseColor(color);
        var trimmed = color.Trim().TrimStart('#');
        return trimmed.Length == 8 && alpha == 0;
    }

    private static (byte Alpha, byte Red, byte Green, byte Blue) ParseColor(string color)
    {
        var trimmed = color.Trim().TrimStart('#');
        byte alpha = 0;
        byte red = 0;
        byte green = 0;
        byte blue = 0;

        if (trimmed.Length == 8
            && byte.TryParse(trimmed[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedAlpha)
            && byte.TryParse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedRed)
            && byte.TryParse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedGreen)
            && byte.TryParse(trimmed.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedBlue))
        {
            alpha = parsedAlpha;
            red = parsedRed;
            green = parsedGreen;
            blue = parsedBlue;
        }
        else if (trimmed.Length == 6
            && byte.TryParse(trimmed[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedRed)
            && byte.TryParse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedGreen)
            && byte.TryParse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedBlue))
        {
            red = parsedRed;
            green = parsedGreen;
            blue = parsedBlue;
        }

        return (alpha, red, green, blue);
    }
}
