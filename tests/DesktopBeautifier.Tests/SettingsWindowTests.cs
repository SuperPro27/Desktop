using System.Threading;
using System.Windows;
using DesktopBeautifier.Models;
using DesktopBeautifier.Views;
using System.Windows.Controls;

namespace DesktopBeautifier.Tests;

public sealed class SettingsWindowTests
{
    [Fact]
    public void Constructor_DoesNotSaveThemeWhileControlsInitialize()
    {
        var saveCount = 0;

        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(AppConfig.CreateDefault(), () => saveCount++);
            window.Close();
        });

        Assert.Equal(0, saveCount);
    }

    [Fact]
    public void Constructor_WhenVisualSectionRequested_HidesTaskbarSection()
    {
        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(AppConfig.CreateDefault(), () => { }, SettingsWindowSection.Visual);
            var visualSection = Assert.IsAssignableFrom<FrameworkElement>(window.FindName("VisualSection"));
            var taskbarSection = Assert.IsAssignableFrom<FrameworkElement>(window.FindName("TaskbarSection"));

            Assert.Equal(Visibility.Visible, visualSection.Visibility);
            Assert.Equal(Visibility.Collapsed, taskbarSection.Visibility);

            window.Close();
        });
    }

    [Fact]
    public void Constructor_UsesManualStartupLocationForMultiMonitorPlacement()
    {
        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(AppConfig.CreateDefault(), () => { });

            Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);

            window.Close();
        });
    }

    [Fact]
    public void Constructor_WhenTaskbarSectionRequested_HidesVisualSection()
    {
        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(AppConfig.CreateDefault(), () => { }, SettingsWindowSection.Taskbar);
            var visualSection = Assert.IsAssignableFrom<FrameworkElement>(window.FindName("VisualSection"));
            var taskbarSection = Assert.IsAssignableFrom<FrameworkElement>(window.FindName("TaskbarSection"));

            Assert.Equal(Visibility.Collapsed, visualSection.Visibility);
            Assert.Equal(Visibility.Visible, taskbarSection.Visibility);

            window.Close();
        });
    }

    [Fact]
    public void Constructor_WhenTaskbarSectionRequested_DoesNotExposeRawColorInput()
    {
        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(AppConfig.CreateDefault(), () => { }, SettingsWindowSection.Taskbar);

            Assert.Null(window.FindName("TaskbarColorBox"));

            window.Close();
        });
    }

    [Fact]
    public void DiagnosticsCheckBox_WhenChanged_UpdatesConfigAndRequestsSave()
    {
        var saveCount = 0;
        var config = AppConfig.CreateDefault();

        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(config, () => saveCount++);
            var checkbox = Assert.IsType<CheckBox>(window.FindName("DiagnosticsLogBox"));

            checkbox.IsChecked = true;

            window.Close();
        });

        Assert.True(config.EnableDiagnostics);
        Assert.Equal(1, saveCount);
    }

    [Fact]
    public void SystemEffectsCheckBox_WhenChanged_UpdatesConfigAndRequestsSave()
    {
        var saveCount = 0;
        var config = AppConfig.CreateDefault();

        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(config, () => saveCount++);
            var checkbox = Assert.IsType<CheckBox>(window.FindName("SystemEffectsEnabledBox"));

            checkbox.IsChecked = true;

            window.Close();
        });

        Assert.True(config.SystemEffects.Enabled);
        Assert.Equal(1, saveCount);
    }

    [Fact]
    public void TaskbarLineCheckBox_WhenChanged_UpdatesDefaultAppearanceAndRequestsSave()
    {
        var saveCount = 0;
        var config = AppConfig.CreateDefault();
        config.SystemEffects.TaskbarTintPreset = "custom";

        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(config, () => saveCount++);
            var checkbox = Assert.IsType<CheckBox>(window.FindName("TaskbarLineBox"));

            checkbox.IsChecked = false;

            window.Close();
        });

        Assert.False(config.SystemEffects.DefaultAppearance.ShowLine);
        Assert.Equal(1, saveCount);
    }

    [Fact]
    public void TaskbarTintPreset_WhenChangedToContrast_AppliesReadableAppearanceAndRequestsSave()
    {
        var saveCount = 0;
        var config = AppConfig.CreateDefault();

        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(config, () => saveCount++);
            var comboBox = Assert.IsType<ComboBox>(window.FindName("TaskbarTintPresetBox"));
            var contrast = comboBox.Items.OfType<ComboBoxItem>()
                .Single(item => string.Equals(item.Tag as string, "contrast", StringComparison.Ordinal));

            comboBox.SelectedItem = contrast;

            window.Close();
        });

        Assert.Equal("contrast", config.SystemEffects.TaskbarTintPreset);
        Assert.Equal("#FFFFFF", config.SystemEffects.DefaultAppearance.Color);
        Assert.Equal(0.92, config.SystemEffects.DefaultAppearance.Opacity);
        Assert.True(config.SystemEffects.DefaultAppearance.ShowLine);
        Assert.Equal(1, saveCount);
    }

    [Fact]
    public void TaskbarOpacitySlider_WhenPresetIsNotCustom_RemainsEnabledAndUpdatesOpacity()
    {
        var saveCount = 0;
        var config = AppConfig.CreateDefault();
        config.SystemEffects.TaskbarTintPreset = "clear";
        config.SystemEffects.Opacity = 0.45;
        config.SystemEffects.DefaultAppearance.Opacity = 0.45;

        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(config, () => saveCount++);
            var slider = Assert.IsType<Slider>(window.FindName("TaskbarOpacitySlider"));

            Assert.True(slider.IsEnabled);

            slider.Value = 68;

            window.Close();
        });

        Assert.Equal("clear", config.SystemEffects.TaskbarTintPreset);
        Assert.Equal(0.68, config.SystemEffects.Opacity);
        Assert.Equal(0.68, config.SystemEffects.DefaultAppearance.Opacity);
        Assert.Equal("#F2F6FA", config.SystemEffects.DefaultAppearance.Color);
        Assert.True(config.SystemEffects.DefaultAppearance.ShowLine);
        Assert.Equal(1, saveCount);
    }

    [Fact]
    public void TaskbarMaterialSlider_WhenPresetIsNotCustom_SwitchesToCustomAndUpdatesGlassParameters()
    {
        var saveCount = 0;
        var config = AppConfig.CreateDefault();
        config.SystemEffects.TaskbarTintPreset = "auto";

        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(config, () => saveCount++);
            var contrastSlider = Assert.IsType<Slider>(window.FindName("TaskbarContrastSlider"));
            var strokeSlider = Assert.IsType<Slider>(window.FindName("TaskbarStrokeSlider"));

            contrastSlider.Value = 52;
            strokeSlider.Value = 46;

            window.Close();
        });

        Assert.Equal("custom", config.SystemEffects.TaskbarTintPreset);
        Assert.Equal(0.52, config.SystemEffects.DefaultAppearance.LuminosityOpacity);
        Assert.Equal(0.46, config.SystemEffects.DefaultAppearance.StrokeOpacity);
        Assert.True(config.SystemEffects.DefaultAppearance.ShowLine);
        Assert.True(saveCount >= 1);
    }

    [Fact]
    public void TaskbarContrastSlider_WhenCustomColorIsTransparent_IsDisabled()
    {
        RunOnStaThread(() =>
        {
            var config = AppConfig.CreateDefault();
            config.SystemEffects.TaskbarTintPreset = "custom";
            config.SystemEffects.DefaultAppearance.Color = "#00000000";
            var window = new SettingsWindow(config, () => { }, SettingsWindowSection.Taskbar);
            var contrastSlider = Assert.IsType<Slider>(window.FindName("TaskbarContrastSlider"));

            Assert.False(contrastSlider.IsEnabled);
            Assert.True(contrastSlider.Opacity < 1);

            window.Close();
        });
    }

    [Fact]
    public void TaskbarContrastSlider_WhenTransparentModeSelected_IsDisabled()
    {
        RunOnStaThread(() =>
        {
            var config = AppConfig.CreateDefault();
            config.SystemEffects.TaskbarMode = "transparent";
            config.SystemEffects.TaskbarTintPreset = "custom";
            config.SystemEffects.DefaultAppearance.Mode = "transparent";
            config.SystemEffects.DefaultAppearance.Color = "#F2F6FA";
            var window = new SettingsWindow(config, () => { }, SettingsWindowSection.Taskbar);
            var contrastSlider = Assert.IsType<Slider>(window.FindName("TaskbarContrastSlider"));
            var contrastLabel = Assert.IsType<TextBlock>(window.FindName("TaskbarContrastLabel"));

            Assert.False(contrastSlider.IsEnabled);
            Assert.True(contrastSlider.Opacity < 1);
            Assert.True(contrastLabel.Opacity < 1);

            window.Close();
        });
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception caught)
            {
                exception = caught;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (exception is not null)
        {
            throw exception;
        }
    }
}
