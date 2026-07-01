namespace DesktopBeautifier.Models;

public sealed class SystemEffectsConfig
{
    private static readonly HashSet<string> SupportedTaskbarModes = new(StringComparer.OrdinalIgnoreCase)
    {
        "off",
        "normal",
        "opaque",
        "transparent",
        "clear",
        "acrylic-lite"
    };

    public bool Enabled { get; set; }
    public string TaskbarMode { get; set; } = "acrylic-lite";
    public string TaskbarTintPreset { get; set; } = "auto";
    public double Opacity { get; set; } = 0.72;
    public double BlurRadius { get; set; } = 56;
    public double LuminosityOpacity { get; set; } = 0.42;
    public double StrokeOpacity { get; set; } = 0.34;
    public bool AutoDisableOnFullscreen { get; set; } = true;
    public TaskbarAppearanceConfig DefaultAppearance { get; set; } = new()
    {
        Mode = "acrylic-lite",
        Color = "#F2F6FA",
        Opacity = 0.72,
        ShowLine = true,
        BlurRadius = 56,
        LuminosityOpacity = 0.42,
        StrokeOpacity = 0.34
    };
    public TaskbarAppearanceConfig VisibleWindowAppearance { get; set; } = new()
    {
        Enabled = false,
        Mode = "transparent",
        Color = "#00000000",
        Opacity = 0.72,
        ShowLine = true
    };
    public TaskbarAppearanceConfig MaximizedWindowAppearance { get; set; } = new()
    {
        Mode = "opaque",
        Color = "#CC101215",
        Opacity = 0.9
    };
    public TaskbarAppearanceConfig StartOpenedAppearance { get; set; } = new()
    {
        Mode = "opaque",
        Color = "#CC101215",
        Opacity = 0.9
    };
    public TaskbarAppearanceConfig SearchOpenedAppearance { get; set; } = new()
    {
        Mode = "opaque",
        Color = "#CC101215",
        Opacity = 0.9
    };
    public TaskbarAppearanceConfig TaskViewOpenedAppearance { get; set; } = new()
    {
        Mode = "opaque",
        Color = "#CC101215",
        Opacity = 0.9
    };
    public TaskbarAppearanceConfig BatterySaverAppearance { get; set; } = new()
    {
        Mode = "normal",
        Color = "#00000000",
        Opacity = 1
    };

    public static bool IsSupportedTaskbarMode(string mode)
    {
        return SupportedTaskbarModes.Contains(mode);
    }
}

public sealed class TaskbarAppearanceConfig
{
    public bool Enabled { get; set; } = true;
    public string Mode { get; set; } = "transparent";
    public string Color { get; set; } = "#00000000";
    public double Opacity { get; set; } = 0.72;
    public bool ShowLine { get; set; } = true;
    public double BlurRadius { get; set; } = 56;
    public double LuminosityOpacity { get; set; } = 0.42;
    public double StrokeOpacity { get; set; } = 0.34;
}
