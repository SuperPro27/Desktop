using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public enum TaskbarStateKind
{
    Default,
    VisibleWindow,
    MaximizedWindow,
    StartOpened,
    SearchOpened,
    TaskViewOpened,
    BatterySaver
}

public sealed record TaskbarDynamicState(
    bool HasVisibleWindow = false,
    bool HasMaximizedWindow = false,
    bool IsStartOpened = false,
    bool IsSearchOpened = false,
    bool IsTaskViewOpened = false,
    bool IsBatterySaver = false);

public sealed record ResolvedTaskbarAppearance(
    TaskbarStateKind State,
    bool Enabled,
    string Mode,
    string Color,
    double Opacity,
    bool ShowLine = false,
    double BlurRadius = 0,
    double LuminosityOpacity = 0.35,
    double StrokeOpacity = 0.24);

public static class TaskbarStateResolver
{
    public static ResolvedTaskbarAppearance Resolve(
        SystemEffectsConfig config,
        TaskbarDynamicState state,
        bool lowResourceMode = false)
    {
        if (!config.Enabled)
        {
            return new ResolvedTaskbarAppearance(
                TaskbarStateKind.Default,
                Enabled: false,
                Mode: "normal",
                Color: "#00000000",
                Opacity: 1,
                ShowLine: false);
        }

        var candidate = PickDynamicAppearance(config, state)
            ?? (TaskbarStateKind.Default, config.DefaultAppearance);

        var appearance = ResolveAppearanceForPreset(config, candidate.Item1, candidate.Item2);
        var color = NormalizeColor(appearance.Color);
        var opacity = Math.Clamp(appearance.Opacity, 0, 1);
        var showLine = appearance.ShowLine;
        var blurRadius = Math.Clamp(appearance.BlurRadius, 0, 100);
        var luminosityOpacity = Math.Clamp(appearance.LuminosityOpacity, 0, 1);
        var strokeOpacity = Math.Clamp(appearance.StrokeOpacity, 0, 1);
        if (ShouldUseReadabilityPreset(config, candidate.Item1))
        {
            var preset = TaskbarReadabilityPreset.Resolve(config.TaskbarTintPreset);
            color = preset.Color;
            showLine = preset.ShowLine;
            blurRadius = preset.BlurRadius;
            luminosityOpacity = preset.LuminosityOpacity;
            strokeOpacity = preset.StrokeOpacity;
        }

        var mode = NormalizeMode(appearance.Mode);
        if (lowResourceMode && string.Equals(mode, "acrylic-lite", StringComparison.OrdinalIgnoreCase))
        {
            mode = "transparent";
        }

        return new ResolvedTaskbarAppearance(
            candidate.Item1,
            Enabled: IsEnabledMode(mode),
            mode,
            color,
            opacity,
            showLine,
            blurRadius,
            luminosityOpacity,
            strokeOpacity);
    }

    private static TaskbarAppearanceConfig ResolveAppearanceForPreset(
        SystemEffectsConfig config,
        TaskbarStateKind state,
        TaskbarAppearanceConfig? appearance)
    {
        if (!ShouldUseReadabilityPreset(config, state))
        {
            return appearance ?? new TaskbarAppearanceConfig();
        }

        return config.DefaultAppearance ?? new TaskbarAppearanceConfig();
    }

    private static bool ShouldUseReadabilityPreset(SystemEffectsConfig config, TaskbarStateKind state)
    {
        return state != TaskbarStateKind.BatterySaver
            && !TaskbarReadabilityPreset.IsCustom(config.TaskbarTintPreset);
    }

    private static (TaskbarStateKind, TaskbarAppearanceConfig?)? PickDynamicAppearance(
        SystemEffectsConfig config,
        TaskbarDynamicState state)
    {
        if (state.IsBatterySaver && IsEnabled(config.BatterySaverAppearance))
        {
            return (TaskbarStateKind.BatterySaver, config.BatterySaverAppearance);
        }

        if (state.IsTaskViewOpened && IsEnabled(config.TaskViewOpenedAppearance))
        {
            return (TaskbarStateKind.TaskViewOpened, config.TaskViewOpenedAppearance);
        }

        if (state.IsSearchOpened && IsEnabled(config.SearchOpenedAppearance))
        {
            return (TaskbarStateKind.SearchOpened, config.SearchOpenedAppearance);
        }

        if (state.IsStartOpened && IsEnabled(config.StartOpenedAppearance))
        {
            return (TaskbarStateKind.StartOpened, config.StartOpenedAppearance);
        }

        if (state.HasMaximizedWindow && IsEnabled(config.MaximizedWindowAppearance))
        {
            return (TaskbarStateKind.MaximizedWindow, config.MaximizedWindowAppearance);
        }

        if (state.HasVisibleWindow && IsEnabled(config.VisibleWindowAppearance))
        {
            return (TaskbarStateKind.VisibleWindow, config.VisibleWindowAppearance);
        }

        return null;
    }

    private static bool IsEnabled(TaskbarAppearanceConfig? appearance)
    {
        return appearance is { Enabled: true };
    }

    public static string NormalizeMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return "normal";
        }

        var normalized = mode.Trim().ToLowerInvariant();
        return normalized switch
        {
            "off" => "normal",
            "clear" => "transparent",
            "normal" or "opaque" or "transparent" or "acrylic-lite" => normalized,
            _ => "normal"
        };
    }

    private static bool IsEnabledMode(string mode)
    {
        return !string.Equals(mode, "normal", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeColor(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return "#00000000";
        }

        return color.Trim();
    }
}
