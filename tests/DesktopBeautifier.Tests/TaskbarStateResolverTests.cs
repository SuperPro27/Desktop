using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class TaskbarStateResolverTests
{
    [Fact]
    public void Resolve_WhenSystemEffectsDisabled_RestoresNormalTaskbar()
    {
        var config = AppConfig.CreateDefault().SystemEffects;
        config.Enabled = false;
        config.DefaultAppearance.Mode = "transparent";

        var resolved = TaskbarStateResolver.Resolve(config, new TaskbarDynamicState());

        Assert.Equal(TaskbarStateKind.Default, resolved.State);
        Assert.Equal("normal", resolved.Mode);
        Assert.False(resolved.Enabled);
    }

    [Fact]
    public void Resolve_UsesTranslucentTbPriorityOrder()
    {
        var config = AppConfig.CreateDefault().SystemEffects;
        config.Enabled = true;
        config.DefaultAppearance = new TaskbarAppearanceConfig { Mode = "transparent" };
        config.VisibleWindowAppearance = new TaskbarAppearanceConfig { Mode = "opaque", Enabled = true };
        config.MaximizedWindowAppearance = new TaskbarAppearanceConfig { Mode = "clear", Enabled = true };
        config.StartOpenedAppearance = new TaskbarAppearanceConfig { Mode = "transparent", Enabled = true };
        config.SearchOpenedAppearance = new TaskbarAppearanceConfig { Mode = "opaque", Enabled = true };
        config.TaskViewOpenedAppearance = new TaskbarAppearanceConfig { Mode = "clear", Enabled = true };
        config.BatterySaverAppearance = new TaskbarAppearanceConfig { Mode = "normal", Enabled = true };

        var resolved = TaskbarStateResolver.Resolve(
            config,
            new TaskbarDynamicState(
                HasVisibleWindow: true,
                HasMaximizedWindow: true,
                IsStartOpened: true,
                IsSearchOpened: true,
                IsTaskViewOpened: true,
                IsBatterySaver: true));

        Assert.Equal(TaskbarStateKind.BatterySaver, resolved.State);
        Assert.Equal("normal", resolved.Mode);
    }

    [Fact]
    public void Resolve_SkipsDisabledDynamicAppearance()
    {
        var config = AppConfig.CreateDefault().SystemEffects;
        config.Enabled = true;
        config.DefaultAppearance.Mode = "transparent";
        config.MaximizedWindowAppearance = new TaskbarAppearanceConfig { Mode = "opaque", Enabled = false };
        config.VisibleWindowAppearance = new TaskbarAppearanceConfig { Mode = "clear", Enabled = true };

        var resolved = TaskbarStateResolver.Resolve(
            config,
            new TaskbarDynamicState(HasVisibleWindow: true, HasMaximizedWindow: true));

        Assert.Equal(TaskbarStateKind.VisibleWindow, resolved.State);
        Assert.Equal("transparent", resolved.Mode);
    }

    [Fact]
    public void Resolve_LowResourceModeDowngradesAcrylicLiteToTransparent()
    {
        var config = AppConfig.CreateDefault().SystemEffects;
        config.Enabled = true;
        config.TaskbarTintPreset = "custom";
        config.DefaultAppearance = new TaskbarAppearanceConfig
        {
            Mode = "acrylic-lite",
            Color = "#66334455",
            Opacity = 0.44
        };

        var resolved = TaskbarStateResolver.Resolve(config, new TaskbarDynamicState(), lowResourceMode: true);

        Assert.Equal("transparent", resolved.Mode);
        Assert.Equal("#66334455", resolved.Color);
        Assert.Equal(0.44, resolved.Opacity);
    }

    [Fact]
    public void Resolve_DefaultStateWithAutoReadabilityPreset_OverridesLegacyClearTint()
    {
        var config = AppConfig.CreateDefault().SystemEffects;
        config.Enabled = true;
        config.TaskbarTintPreset = "auto";
        config.DefaultAppearance = new TaskbarAppearanceConfig
        {
            Mode = "acrylic-lite",
            Color = "#00000000",
            Opacity = 0.68,
            ShowLine = false
        };

        var resolved = TaskbarStateResolver.Resolve(config, new TaskbarDynamicState());

        Assert.Equal(TaskbarStateKind.Default, resolved.State);
        Assert.Equal("#F2F6FA", resolved.Color);
        Assert.Equal(0.68, resolved.Opacity);
        Assert.True(resolved.ShowLine);
        Assert.Equal(56, resolved.BlurRadius);
        Assert.Equal(0.42, resolved.LuminosityOpacity);
        Assert.Equal(0.34, resolved.StrokeOpacity);
    }

    [Fact]
    public void Resolve_DefaultStateWithCustomReadabilityPreset_KeepsConfiguredTint()
    {
        var config = AppConfig.CreateDefault().SystemEffects;
        config.Enabled = true;
        config.TaskbarTintPreset = "custom";
        config.DefaultAppearance = new TaskbarAppearanceConfig
        {
            Mode = "acrylic-lite",
            Color = "#11223344",
            Opacity = 0.33,
            ShowLine = false,
            BlurRadius = 18,
            LuminosityOpacity = 0.35,
            StrokeOpacity = 0.24
        };

        var resolved = TaskbarStateResolver.Resolve(config, new TaskbarDynamicState());

        Assert.Equal("#11223344", resolved.Color);
        Assert.Equal(0.33, resolved.Opacity);
        Assert.False(resolved.ShowLine);
        Assert.Equal(18, resolved.BlurRadius);
        Assert.Equal(0.35, resolved.LuminosityOpacity);
        Assert.Equal(0.24, resolved.StrokeOpacity);
    }

    [Fact]
    public void Resolve_MaximizedWindowWithAutoReadabilityPreset_InheritsDefaultPresetAppearance()
    {
        var config = AppConfig.CreateDefault().SystemEffects;
        config.Enabled = true;
        config.TaskbarTintPreset = "auto";
        config.DefaultAppearance = new TaskbarAppearanceConfig
        {
            Mode = "acrylic-lite",
            Color = "#F2F6FA",
            Opacity = 0.68,
            ShowLine = true
        };
        config.MaximizedWindowAppearance = new TaskbarAppearanceConfig
        {
            Enabled = true,
            Mode = "opaque",
            Color = "#CC101215",
            Opacity = 0.9,
            ShowLine = false
        };

        var resolved = TaskbarStateResolver.Resolve(
            config,
            new TaskbarDynamicState(HasVisibleWindow: true, HasMaximizedWindow: true));

        Assert.Equal(TaskbarStateKind.MaximizedWindow, resolved.State);
        Assert.Equal("acrylic-lite", resolved.Mode);
        Assert.Equal("#F2F6FA", resolved.Color);
        Assert.Equal(0.68, resolved.Opacity);
        Assert.True(resolved.ShowLine);
    }

    [Fact]
    public void Resolve_MaximizedWindowWithCustomReadabilityPreset_KeepsDynamicAppearance()
    {
        var config = AppConfig.CreateDefault().SystemEffects;
        config.Enabled = true;
        config.TaskbarTintPreset = "custom";
        config.MaximizedWindowAppearance = new TaskbarAppearanceConfig
        {
            Enabled = true,
            Mode = "opaque",
            Color = "#CC101215",
            Opacity = 0.9,
            ShowLine = false
        };

        var resolved = TaskbarStateResolver.Resolve(
            config,
            new TaskbarDynamicState(HasVisibleWindow: true, HasMaximizedWindow: true));

        Assert.Equal(TaskbarStateKind.MaximizedWindow, resolved.State);
        Assert.Equal("opaque", resolved.Mode);
        Assert.Equal("#CC101215", resolved.Color);
        Assert.Equal(0.9, resolved.Opacity);
        Assert.False(resolved.ShowLine);
    }
}
