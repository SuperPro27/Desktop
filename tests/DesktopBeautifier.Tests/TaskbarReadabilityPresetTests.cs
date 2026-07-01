using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class TaskbarReadabilityPresetTests
{
    [Fact]
    public void Resolve_Auto_ReturnsReadableLightTint()
    {
        var preset = TaskbarReadabilityPreset.Resolve("auto");

        Assert.Equal("auto", preset.Id);
        Assert.Equal("#F2F6FA", preset.Color);
        Assert.Equal(0.72, preset.Opacity);
        Assert.True(preset.ShowLine);
        Assert.Equal(56, preset.BlurRadius);
        Assert.Equal(0.42, preset.LuminosityOpacity);
        Assert.Equal(0.34, preset.StrokeOpacity);
    }

    [Fact]
    public void Normalize_UnknownPreset_ReturnsAuto()
    {
        var preset = TaskbarReadabilityPreset.Normalize("unknown");

        Assert.Equal("auto", preset);
    }
}
