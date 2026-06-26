using System.Windows;
using System.Windows.Media;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed record ThemeFenceStyle(
    double Opacity,
    double CornerRadius,
    double BorderOpacity,
    double HeaderOpacity,
    double ItemHoverOpacity,
    double SelectedItemOpacity,
    double ShadowOpacity);

public static class ThemeStyleService
{
    public static ThemeFenceStyle CreateFenceStyle(ThemeConfig theme)
    {
        var lowResource = theme.LowResourceMode;
        return new ThemeFenceStyle(
            Clamp(theme.Opacity, 0.34, 1),
            Clamp(theme.CornerRadius, 4, 20),
            Clamp(theme.BorderOpacity, 0, 1),
            Clamp(theme.HeaderOpacity, 0, 1),
            lowResource ? Math.Min(0.06, Clamp(theme.ItemHoverOpacity, 0, 1)) : Clamp(theme.ItemHoverOpacity, 0, 1),
            lowResource ? Math.Min(0.16, Clamp(theme.SelectedItemOpacity, 0, 1)) : Clamp(theme.SelectedItemOpacity, 0, 1),
            lowResource ? 0.05 : 0.14);
    }

    public static void ApplyToResources(ResourceDictionary resources, ThemeConfig theme)
    {
        var style = CreateFenceStyle(theme);
        resources["FenceBackgroundBrush"] = CreateBrush(18, 21, 24, style.Opacity);
        resources["FenceBorderBrush"] = CreateBrush(255, 255, 255, style.BorderOpacity);
        resources["FenceHeaderBrush"] = CreateBrush(255, 255, 255, style.HeaderOpacity);
        resources["FenceHeaderBorderBrush"] = CreateBrush(255, 255, 255, style.BorderOpacity * 0.56);
        resources["FenceItemHoverBrush"] = CreateBrush(255, 255, 255, style.ItemHoverOpacity);
        resources["FenceItemSelectedBrush"] = CreateBrush(125, 200, 255, style.SelectedItemOpacity);
        resources["FenceDropTargetBrush"] = CreateBrush(28, 34, 38, Math.Min(1, style.Opacity + 0.10));
        resources["FenceInsertionBrush"] = CreateBrush(125, 200, 255, 0.88);
        resources["FenceSnapHintBrush"] = CreateBrush(170, 215, 255, theme.LowResourceMode ? 0.30 : 0.58);
        resources["FenceSnapGuideBrush"] = CreateBrush(170, 215, 255, theme.LowResourceMode ? 0.42 : 0.62);
        resources["FenceChromeButtonBrush"] = CreateBrush(255, 255, 255, 0.08);
        resources["FenceChromeButtonHoverBrush"] = CreateBrush(255, 255, 255, 0.16);
        resources["FenceChromeButtonPressedBrush"] = CreateBrush(255, 255, 255, 0.22);
        resources["FenceMenuBackgroundBrush"] = CreateBrush(35, 38, 42, 0.90);
        resources["FenceMenuHoverBrush"] = CreateBrush(255, 255, 255, 0.12);
        resources["FenceCornerRadius"] = new CornerRadius(style.CornerRadius);
        resources["FenceHeaderCornerRadius"] = new CornerRadius(style.CornerRadius, style.CornerRadius, 0, 0);
        resources["FenceItemCornerRadius"] = new CornerRadius(Math.Max(5, style.CornerRadius - 4));
        resources["FenceResizeCornerBrush"] = CreateBrush(255, 255, 255, 0.20);
    }

    private static SolidColorBrush CreateBrush(byte red, byte green, byte blue, double opacity)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(
            (byte)Math.Round(Clamp(opacity, 0, 1) * 255),
            red,
            green,
            blue));
        brush.Freeze();
        return brush;
    }

    private static double Clamp(double value, double min, double max)
    {
        if (double.IsNaN(value))
        {
            return min;
        }

        return Math.Min(max, Math.Max(min, value));
    }
}
