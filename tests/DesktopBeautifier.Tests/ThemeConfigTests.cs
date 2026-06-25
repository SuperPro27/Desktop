using DesktopBeautifier.Models;

namespace DesktopBeautifier.Tests;

public sealed class ThemeConfigTests
{
    [Fact]
    public void CreateDefault_UsesFencesVisualDemoDefaults()
    {
        var theme = new ThemeConfig();

        Assert.Equal(0.58, theme.Opacity);
        Assert.False(theme.BlurEnabled);
        Assert.Equal(12, theme.CornerRadius);
        Assert.Equal("medium", theme.DefaultIconSize);
        Assert.True(theme.DefaultShowLabels);
        Assert.Equal(0.28, theme.BorderOpacity);
        Assert.Equal(0.22, theme.HeaderOpacity);
        Assert.Equal(0.10, theme.ItemHoverOpacity);
        Assert.Equal(0.24, theme.SelectedItemOpacity);
    }
}
