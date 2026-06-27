namespace DesktopBeautifier.Models;

public sealed class SystemEffectsConfig
{
    private static readonly HashSet<string> SupportedTaskbarModes = new(StringComparer.OrdinalIgnoreCase)
    {
        "off",
        "transparent",
        "acrylic-lite"
    };

    public bool Enabled { get; set; }
    public string TaskbarMode { get; set; } = "off";
    public double Opacity { get; set; } = 0.72;
    public bool AutoDisableOnFullscreen { get; set; } = true;

    public static bool IsSupportedTaskbarMode(string mode)
    {
        return SupportedTaskbarModes.Contains(mode);
    }
}
