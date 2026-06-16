namespace DesktopBeautifier.Models;

public sealed class ThemeConfig
{
    public double Opacity { get; set; } = 0.72;
    public bool BlurEnabled { get; set; } = true;
    public double CornerRadius { get; set; } = 12;
    public string DefaultIconSize { get; set; } = "medium";
    public bool LowResourceMode { get; set; }
}
