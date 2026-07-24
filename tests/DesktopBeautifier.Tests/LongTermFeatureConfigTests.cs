using DesktopBeautifier.Models;

namespace DesktopBeautifier.Tests;

public sealed class LongTermFeatureConfigTests
{
    [Fact]
    public void CreateDefault_InitializesLongTermModulesDisabled()
    {
        var config = AppConfig.CreateDefault();

        Assert.Equal(8, config.Version);
        Assert.NotNull(config.NativeDesktopLayout);
        Assert.True(config.NativeDesktopLayout.Enabled);
        Assert.NotNull(config.MonitorLayout);
        Assert.NotNull(config.SystemEffects);
        Assert.False(config.SystemEffects.Enabled);
        Assert.Equal("acrylic-lite", config.SystemEffects.TaskbarMode);
        Assert.Equal("auto", config.SystemEffects.TaskbarTintPreset);
        Assert.Equal(0.72, config.SystemEffects.Opacity);
        Assert.True(config.SystemEffects.AutoDisableOnFullscreen);
        Assert.Equal("acrylic-lite", config.SystemEffects.DefaultAppearance.Mode);
        Assert.Equal("#F2F6FA", config.SystemEffects.DefaultAppearance.Color);
        Assert.Equal(0.72, config.SystemEffects.DefaultAppearance.Opacity);
        Assert.True(config.SystemEffects.DefaultAppearance.ShowLine);
        Assert.True(config.SystemEffects.MaximizedWindowAppearance.Enabled);
        Assert.True(config.SystemEffects.StartOpenedAppearance.Enabled);
        Assert.True(config.SystemEffects.SearchOpenedAppearance.Enabled);
        Assert.True(config.SystemEffects.TaskViewOpenedAppearance.Enabled);
        Assert.True(config.SystemEffects.BatterySaverAppearance.Enabled);
        Assert.NotNull(config.Widgets);
        Assert.Empty(config.Widgets);
    }

    [Fact]
    public void WidgetConfig_DefaultsUseConservativeRefresh()
    {
        var widget = new WidgetConfig();

        Assert.NotEqual(string.Empty, widget.Id);
        Assert.Equal("clock", widget.Type);
        Assert.Equal(10, widget.RefreshIntervalSeconds);
        Assert.Empty(widget.Settings);
    }

    [Fact]
    public void SystemEffectsConfig_AllowsOnlySupportedTaskbarModes()
    {
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("off"));
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("normal"));
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("opaque"));
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("clear"));
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("transparent"));
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("acrylic-lite"));
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("ACRYLIC-LITE"));
        Assert.False(SystemEffectsConfig.IsSupportedTaskbarMode("animated"));
        Assert.False(SystemEffectsConfig.IsSupportedTaskbarMode("blur"));
    }
}
