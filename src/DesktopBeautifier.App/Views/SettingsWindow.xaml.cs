using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Views;

public enum SettingsWindowSection
{
    Visual,
    Taskbar
}

public partial class SettingsWindow : Window
{
    private readonly AppConfig _config;
    private readonly Action _onThemeChanged;
    private string _taskbarColor = "#00000000";
    private bool _isLoading = true;

    public SettingsWindow(AppConfig config, Action onThemeChanged, SettingsWindowSection section = SettingsWindowSection.Visual)
    {
        _config = config;
        _onThemeChanged = onThemeChanged;
        InitializeComponent();
        LoadTheme(_config.Theme);
        LoadSystemEffects(_config.SystemEffects);
        ShowSection(section);
    }

    public void ShowSection(SettingsWindowSection section)
    {
        VisualSection.Visibility = section == SettingsWindowSection.Visual
            ? Visibility.Visible
            : Visibility.Collapsed;
        TaskbarSection.Visibility = section == SettingsWindowSection.Taskbar
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (section == SettingsWindowSection.Taskbar)
        {
            SettingsTitle.Text = "任务栏设置";
            SettingsSubtitle.Text = "这些参数会实时作用到 Windows 任务栏。";
            SettingsHint.Visibility = Visibility.Collapsed;
        }
        else
        {
            SettingsTitle.Text = "视觉设置";
            SettingsSubtitle.Text = "这些参数会实时作用到桌面分区。";
            SettingsHint.Visibility = Visibility.Visible;
        }
    }

    private void LoadTheme(ThemeConfig theme)
    {
        _isLoading = true;
        OpacitySlider.Value = Math.Round(theme.Opacity * 100);
        RadiusSlider.Value = theme.CornerRadius;
        BorderSlider.Value = Math.Round(theme.BorderOpacity * 100);
        HeaderSlider.Value = Math.Round(theme.HeaderOpacity * 100);
        DefaultShowLabelsBox.IsChecked = theme.DefaultShowLabels;
        LowResourceModeBox.IsChecked = theme.LowResourceMode;
        DiagnosticsLogBox.IsChecked = _config.EnableDiagnostics;
        SelectIconSize(theme.DefaultIconSize);
        RefreshLabels();
        _isLoading = false;
    }

    private void OnThemeControlChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoading)
        {
            return;
        }

        SaveThemeFromControls();
    }

    private void OnSystemEffectsControlChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoading)
        {
            return;
        }

        SaveSystemEffectsFromControls(notify: true);
    }

    private void OnSliderPreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not Slider slider || FindAncestor<Thumb>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        slider.Focus();
        var position = e.GetPosition(slider);
        slider.Value = SliderJumpToPoint.CalculateValue(
            slider.Minimum,
            slider.Maximum,
            slider.ActualWidth,
            position.X);
        e.Handled = true;
    }

    private void OnClearPresetClick(object sender, RoutedEventArgs e)
    {
        ApplyPreset(58, 12, 28, 18, lowResourceMode: false);
    }

    private void OnSolidPresetClick(object sender, RoutedEventArgs e)
    {
        ApplyPreset(70, 10, 34, 24, lowResourceMode: false);
    }

    private void OnLowResourcePresetClick(object sender, RoutedEventArgs e)
    {
        ApplyPreset(82, 7, 22, 14, lowResourceMode: true);
    }

    private void OnResetDefaultsClick(object sender, RoutedEventArgs e)
    {
        _config.Theme = new ThemeConfig();
        _config.SystemEffects = new SystemEffectsConfig();
        LoadTheme(_config.Theme);
        LoadSystemEffects(_config.SystemEffects);
        _onThemeChanged();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ApplyPreset(
        double opacity,
        double radius,
        double border,
        double header,
        bool lowResourceMode)
    {
        _isLoading = true;
        OpacitySlider.Value = opacity;
        RadiusSlider.Value = radius;
        BorderSlider.Value = border;
        HeaderSlider.Value = header;
        LowResourceModeBox.IsChecked = lowResourceMode;
        _isLoading = false;
        SaveThemeFromControls();
    }

    private void SaveThemeFromControls()
    {
        var theme = _config.Theme;
        theme.Opacity = OpacitySlider.Value / 100;
        theme.CornerRadius = RadiusSlider.Value;
        theme.BorderOpacity = BorderSlider.Value / 100;
        theme.HeaderOpacity = HeaderSlider.Value / 100;
        theme.DefaultShowLabels = DefaultShowLabelsBox.IsChecked == true;
        theme.LowResourceMode = LowResourceModeBox.IsChecked == true;
        theme.BlurEnabled = false;
        theme.DefaultIconSize = GetSelectedIconSize();
        _config.EnableDiagnostics = DiagnosticsLogBox.IsChecked == true;
        FenceMenuTrace.Configure(_config.EnableDiagnostics);
        SaveSystemEffectsFromControls(notify: false);
        RefreshLabels();
        _onThemeChanged();
    }

    private void LoadSystemEffects(SystemEffectsConfig effects)
    {
        _isLoading = true;
        SystemEffectsEnabledBox.IsChecked = effects.Enabled;
        SelectTaskbarMode(effects.TaskbarMode);
        SelectTaskbarTintPreset(effects.TaskbarTintPreset);
        TaskbarOpacitySlider.Value = Math.Round(effects.Opacity * 100);
        TaskbarContrastSlider.Value = Math.Round(effects.DefaultAppearance.LuminosityOpacity * 100);
        TaskbarStrokeSlider.Value = Math.Round(effects.DefaultAppearance.StrokeOpacity * 100);
        _taskbarColor = effects.DefaultAppearance.Color;
        TaskbarLineBox.IsChecked = effects.DefaultAppearance.ShowLine;
        VisibleWindowRuleBox.IsChecked = effects.VisibleWindowAppearance.Enabled;
        MaximizedWindowRuleBox.IsChecked = effects.MaximizedWindowAppearance.Enabled;
        StartOpenedRuleBox.IsChecked = effects.StartOpenedAppearance.Enabled;
        SearchOpenedRuleBox.IsChecked = effects.SearchOpenedAppearance.Enabled;
        TaskViewOpenedRuleBox.IsChecked = effects.TaskViewOpenedAppearance.Enabled;
        BatterySaverRuleBox.IsChecked = effects.BatterySaverAppearance.Enabled;
        UpdateTaskbarModeAvailability();
        UpdateTaskbarTintControlState();
        RefreshLabels();
        _isLoading = false;
    }

    private void OnTaskbarTintPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading)
        {
            return;
        }

        var preset = GetSelectedTaskbarTintPreset();
        if (!TaskbarReadabilityPreset.IsCustom(preset))
        {
            ApplyTaskbarReadabilityPresetToControls(preset);
        }

        SaveSystemEffectsFromControls(notify: true);
    }

    private void OnTaskbarMaterialSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading)
        {
            return;
        }

        if (!TaskbarReadabilityPreset.IsCustom(GetSelectedTaskbarTintPreset()))
        {
            var wasLoading = _isLoading;
            _isLoading = true;
            try
            {
                SelectTaskbarTintPreset(TaskbarReadabilityPreset.Custom);
            }
            finally
            {
                _isLoading = wasLoading;
            }
        }

        if (ReferenceEquals(sender, TaskbarStrokeSlider) && TaskbarStrokeSlider.Value > 0)
        {
            TaskbarLineBox.IsChecked = true;
        }

        SaveSystemEffectsFromControls(notify: true);
    }

    private void SaveSystemEffectsFromControls(bool notify)
    {
        var effects = _config.SystemEffects;
        UpdateTaskbarModeAvailability();

        var mode = GetSelectedTaskbarMode();
        if (_config.Theme.LowResourceMode && string.Equals(mode, "acrylic-lite", StringComparison.OrdinalIgnoreCase))
        {
            mode = "transparent";
            SelectTaskbarMode(mode);
        }

        effects.Enabled = SystemEffectsEnabledBox.IsChecked == true;
        effects.TaskbarMode = mode;
        effects.TaskbarTintPreset = GetSelectedTaskbarTintPreset();
        var opacity = TaskbarOpacitySlider.Value / 100;
        var blurRadius = effects.DefaultAppearance.BlurRadius;
        var luminosityOpacity = TaskbarContrastSlider.Value / 100;
        var strokeOpacity = TaskbarStrokeSlider.Value / 100;
        var color = NormalizeTaskbarColor(_taskbarColor);
        var showLine = TaskbarLineBox.IsChecked == true;
        if (!TaskbarReadabilityPreset.IsCustom(effects.TaskbarTintPreset))
        {
            var preset = TaskbarReadabilityPreset.Resolve(effects.TaskbarTintPreset);
            color = preset.Color;
            showLine = preset.ShowLine;
            blurRadius = preset.BlurRadius;
            luminosityOpacity = preset.LuminosityOpacity;
            strokeOpacity = preset.StrokeOpacity;
        }
        _taskbarColor = color;

        effects.Opacity = opacity;
        effects.BlurRadius = blurRadius;
        effects.LuminosityOpacity = luminosityOpacity;
        effects.StrokeOpacity = strokeOpacity;
        effects.AutoDisableOnFullscreen = MaximizedWindowRuleBox.IsChecked == true;
        effects.DefaultAppearance.Mode = mode == "off" ? "normal" : mode;
        effects.DefaultAppearance.Opacity = opacity;
        effects.DefaultAppearance.Color = color;
        effects.DefaultAppearance.ShowLine = showLine;
        effects.DefaultAppearance.BlurRadius = blurRadius;
        effects.DefaultAppearance.LuminosityOpacity = luminosityOpacity;
        effects.DefaultAppearance.StrokeOpacity = strokeOpacity;
        effects.VisibleWindowAppearance.Enabled = VisibleWindowRuleBox.IsChecked == true;
        effects.MaximizedWindowAppearance.Enabled = MaximizedWindowRuleBox.IsChecked == true;
        effects.StartOpenedAppearance.Enabled = StartOpenedRuleBox.IsChecked == true;
        effects.SearchOpenedAppearance.Enabled = SearchOpenedRuleBox.IsChecked == true;
        effects.TaskViewOpenedAppearance.Enabled = TaskViewOpenedRuleBox.IsChecked == true;
        effects.BatterySaverAppearance.Enabled = BatterySaverRuleBox.IsChecked == true;

        UpdateTaskbarTintControlState();
        RefreshLabels();
        if (notify)
        {
            _onThemeChanged();
        }
    }

    private void RefreshLabels()
    {
        OpacityLabel.Text = $"分区透明度  {OpacitySlider.Value:0}%";
        RadiusLabel.Text = $"圆角  {RadiusSlider.Value:0}px";
        BorderLabel.Text = $"边框强度  {BorderSlider.Value:0}%";
        HeaderLabel.Text = $"标题栏透明度  {HeaderSlider.Value:0}%";
        TaskbarOpacityLabel.Text = $"任务栏透明度  {TaskbarOpacitySlider.Value:0}%";
        TaskbarContrastLabel.Text = $"玻璃对比度  {TaskbarContrastSlider.Value:0}%";
        TaskbarStrokeLabel.Text = $"描边强度  {TaskbarStrokeSlider.Value:0}%";
    }

    private void SelectIconSize(string iconSize)
    {
        foreach (var item in DefaultIconSizeBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, iconSize, StringComparison.Ordinal))
            {
                DefaultIconSizeBox.SelectedItem = item;
                return;
            }
        }

        DefaultIconSizeBox.SelectedIndex = 1;
    }

    private string GetSelectedIconSize()
    {
        return DefaultIconSizeBox.SelectedItem is ComboBoxItem { Tag: string value }
            ? value
            : "medium";
    }

    private void SelectTaskbarMode(string mode)
    {
        var normalized = NormalizeTaskbarModeForSelection(mode);
        foreach (var item in TaskbarModeBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, normalized, StringComparison.Ordinal))
            {
                TaskbarModeBox.SelectedItem = item;
                return;
            }
        }

        TaskbarModeBox.SelectedIndex = 0;
    }

    private string GetSelectedTaskbarMode()
    {
        return TaskbarModeBox.SelectedItem is ComboBoxItem { Tag: string value }
            ? value
            : "off";
    }

    private void SelectTaskbarTintPreset(string? preset)
    {
        var normalized = TaskbarReadabilityPreset.Normalize(preset);
        foreach (var item in TaskbarTintPresetBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, normalized, StringComparison.Ordinal))
            {
                TaskbarTintPresetBox.SelectedItem = item;
                return;
            }
        }

        TaskbarTintPresetBox.SelectedIndex = 0;
    }

    private string GetSelectedTaskbarTintPreset()
    {
        return TaskbarTintPresetBox.SelectedItem is ComboBoxItem { Tag: string value }
            ? value
            : TaskbarReadabilityPreset.Auto;
    }

    private void ApplyTaskbarReadabilityPresetToControls(string? preset)
    {
        var value = TaskbarReadabilityPreset.Resolve(preset);
        var wasLoading = _isLoading;
        _isLoading = true;
        try
        {
            TaskbarOpacitySlider.Value = Math.Round(value.Opacity * 100);
            TaskbarContrastSlider.Value = Math.Round(value.LuminosityOpacity * 100);
            TaskbarStrokeSlider.Value = Math.Round(value.StrokeOpacity * 100);
            _taskbarColor = value.Color;
            TaskbarLineBox.IsChecked = value.ShowLine;
        }
        finally
        {
            _isLoading = wasLoading;
        }
    }

    private void UpdateTaskbarTintControlState()
    {
        var isCustom = TaskbarReadabilityPreset.IsCustom(GetSelectedTaskbarTintPreset());
        var hasTransparentTint = HasTransparentTaskbarTint(_taskbarColor);
        var isAcrylicMode = string.Equals(GetSelectedTaskbarMode(), "acrylic-lite", StringComparison.Ordinal);
        var isContrastEnabled = isAcrylicMode && (!isCustom || !hasTransparentTint);
        TaskbarOpacitySlider.IsEnabled = true;
        TaskbarContrastSlider.IsEnabled = isContrastEnabled;
        TaskbarContrastSlider.Opacity = isContrastEnabled ? 1 : 0.42;
        TaskbarContrastLabel.Opacity = isContrastEnabled ? 1 : 0.42;
        TaskbarLineBox.IsEnabled = isCustom;
    }

    private void UpdateTaskbarModeAvailability()
    {
        var lowResourceMode = LowResourceModeBox.IsChecked == true;
        foreach (var item in TaskbarModeBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, "acrylic-lite", StringComparison.Ordinal))
            {
                item.IsEnabled = !lowResourceMode;
            }
        }
    }

    private static string NormalizeTaskbarModeForSelection(string mode)
    {
        return TaskbarStateResolver.NormalizeMode(mode) switch
        {
            "normal" => "off",
            "opaque" => "opaque",
            "acrylic-lite" => "acrylic-lite",
            _ => "transparent"
        };
    }

    private static string NormalizeTaskbarColor(string color)
    {
        return string.IsNullOrWhiteSpace(color)
            ? "#00000000"
            : color.Trim();
    }

    private static bool HasTransparentTaskbarTint(string color)
    {
        var trimmed = color.Trim().TrimStart('#');
        return trimmed.Length == 8
            && byte.TryParse(trimmed[..2], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var alpha)
            && alpha == 0;
    }

    private static T? FindAncestor<T>(DependencyObject? source)
        where T : DependencyObject
    {
        while (source is not null)
        {
            if (source is T matched)
            {
                return matched;
            }

            source = source is Visual or Visual3D
                ? VisualTreeHelper.GetParent(source)
                : null;
        }

        return null;
    }
}
