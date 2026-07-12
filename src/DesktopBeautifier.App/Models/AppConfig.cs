namespace DesktopBeautifier.Models;

public sealed class AppConfig
{
    public int Version { get; set; } = 8;
    public ThemeConfig Theme { get; set; } = new();
    public MonitorLayoutConfig MonitorLayout { get; set; } = new();
    public SystemEffectsConfig SystemEffects { get; set; } = new();
    public bool HideNativeDesktopIcons { get; set; }
    public bool StartWithWindows { get; set; }
    public bool EnableDiagnostics { get; set; }
    public string NativeFenceEnhancementMode { get; set; } = "native-layout";
    public List<FenceConfig> Fences { get; set; } = [];
    public List<DesktopItemLayoutConfig> DesktopItemLayouts { get; set; } = [];
    public List<WidgetConfig> Widgets { get; set; } = [];

    public static AppConfig CreateDefault()
    {
        return new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "default",
                    Title = "默认分区"
                }
            ]
        };
    }
}
