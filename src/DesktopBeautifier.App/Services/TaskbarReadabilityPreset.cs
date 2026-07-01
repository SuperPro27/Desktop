namespace DesktopBeautifier.Services;

public sealed record TaskbarReadabilityPresetValue(
    string Id,
    string Color,
    double Opacity,
    bool ShowLine,
    double BlurRadius,
    double LuminosityOpacity,
    double StrokeOpacity);

public static class TaskbarReadabilityPreset
{
    public const string Auto = "auto";
    public const string Custom = "custom";

    public static TaskbarReadabilityPresetValue Resolve(string? preset)
    {
        return Normalize(preset) switch
        {
            "clear" => new TaskbarReadabilityPresetValue("clear", "#F2F6FA", 0.45, true, 44, 0.32, 0.24),
            "soft" => new TaskbarReadabilityPresetValue("soft", "#F2F6FA", 0.62, true, 52, 0.38, 0.30),
            "readable" => new TaskbarReadabilityPresetValue("readable", "#F2F6FA", 0.78, true, 62, 0.48, 0.42),
            "contrast" => new TaskbarReadabilityPresetValue("contrast", "#FFFFFF", 0.92, true, 70, 0.58, 0.58),
            _ => new TaskbarReadabilityPresetValue(Auto, "#F2F6FA", 0.72, true, 56, 0.42, 0.34)
        };
    }

    public static string Normalize(string? preset)
    {
        if (string.IsNullOrWhiteSpace(preset))
        {
            return Auto;
        }

        var normalized = preset.Trim().ToLowerInvariant();
        return normalized is Auto or "clear" or "soft" or "readable" or "contrast" or Custom
            ? normalized
            : Auto;
    }

    public static bool IsCustom(string? preset)
    {
        return string.Equals(Normalize(preset), Custom, StringComparison.Ordinal);
    }
}
