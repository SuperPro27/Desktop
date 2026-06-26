using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Views;

public partial class SettingsWindow : Window
{
    private readonly AppConfig _config;
    private readonly Action _onThemeChanged;
    private bool _isLoading = true;

    public SettingsWindow(AppConfig config, Action onThemeChanged)
    {
        _config = config;
        _onThemeChanged = onThemeChanged;
        InitializeComponent();
        LoadTheme(_config.Theme);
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
        LoadTheme(_config.Theme);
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
        RefreshLabels();
        _onThemeChanged();
    }

    private void RefreshLabels()
    {
        OpacityLabel.Text = $"分区透明度  {OpacitySlider.Value:0}%";
        RadiusLabel.Text = $"圆角  {RadiusSlider.Value:0}px";
        BorderLabel.Text = $"边框强度  {BorderSlider.Value:0}%";
        HeaderLabel.Text = $"标题栏透明度  {HeaderSlider.Value:0}%";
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
