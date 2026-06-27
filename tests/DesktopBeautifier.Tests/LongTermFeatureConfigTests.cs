using DesktopBeautifier.Models;

namespace DesktopBeautifier.Tests;

public sealed class LongTermFeatureConfigTests
{
    [Fact]
    public void CreateDefault_InitializesLongTermModulesDisabled()
    {
        var config = AppConfig.CreateDefault();

        Assert.Equal(3, config.Version);
        Assert.NotNull(config.MonitorLayout);
        Assert.NotNull(config.SystemEffects);
        Assert.False(config.SystemEffects.Enabled);
        Assert.Equal("off", config.SystemEffects.TaskbarMode);
        Assert.Equal(0.72, config.SystemEffects.Opacity);
        Assert.True(config.SystemEffects.AutoDisableOnFullscreen);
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
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("transparent"));
        Assert.True(SystemEffectsConfig.IsSupportedTaskbarMode("acrylic-lite"));
        Assert.False(SystemEffectsConfig.IsSupportedTaskbarMode("animated"));
    }
}
