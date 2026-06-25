namespace DesktopBeautifier.Models;

public sealed class ThemeConfig
{
    public double Opacity { get; set; } = 0.58;
    public bool BlurEnabled { get; set; }
    public double CornerRadius { get; set; } = 12;
    public string DefaultIconSize { get; set; } = "medium";
    public bool DefaultShowLabels { get; set; } = true;
    public double BorderOpacity { get; set; } = 0.28;
    public double HeaderOpacity { get; set; } = 0.22;
    public double ItemHoverOpacity { get; set; } = 0.10;
    public double SelectedItemOpacity { get; set; } = 0.24;
    public bool LowResourceMode { get; set; }
}
