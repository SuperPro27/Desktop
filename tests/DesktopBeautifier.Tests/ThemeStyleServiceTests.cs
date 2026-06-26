using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using System.Windows;

namespace DesktopBeautifier.Tests;

public sealed class ThemeStyleServiceTests
{
    [Fact]
    public void CreateFenceStyle_ClampsValuesForWpfBinding()
    {
        var style = ThemeStyleService.CreateFenceStyle(new ThemeConfig
        {
            Opacity = 1.8,
            CornerRadius = -4,
            BorderOpacity = 2,
            HeaderOpacity = -1,
            ItemHoverOpacity = 0.11,
            SelectedItemOpacity = 0.24
        });

        Assert.Equal(1, style.Opacity);
        Assert.Equal(4, style.CornerRadius);
        Assert.Equal(1, style.BorderOpacity);
        Assert.Equal(0, style.HeaderOpacity);
        Assert.Equal(0.11, style.ItemHoverOpacity);
        Assert.Equal(0.24, style.SelectedItemOpacity);
    }

    [Fact]
    public void CreateFenceStyle_LowResourceModeReducesShadow()
    {
        var style = ThemeStyleService.CreateFenceStyle(new ThemeConfig
        {
            ItemHoverOpacity = 0.20,
            SelectedItemOpacity = 0.30,
            LowResourceMode = true
        });

        Assert.Equal(0.05, style.ShadowOpacity);
        Assert.Equal(0.06, style.ItemHoverOpacity);
        Assert.Equal(0.16, style.SelectedItemOpacity);
    }

    [Fact]
    public void ApplyToResources_CreatesTopOnlyHeaderCornerRadius()
    {
        var resources = new ResourceDictionary();

        ThemeStyleService.ApplyToResources(resources, new ThemeConfig
        {
            CornerRadius = 12
        });

        var radius = Assert.IsType<CornerRadius>(resources["FenceHeaderCornerRadius"]);
        Assert.Equal(12, radius.TopLeft);
        Assert.Equal(12, radius.TopRight);
        Assert.Equal(0, radius.BottomRight);
        Assert.Equal(0, radius.BottomLeft);
    }

    [Fact]
    public void ApplyToResources_CreatesSnapHintBrush()
    {
        var resources = new ResourceDictionary();

        ThemeStyleService.ApplyToResources(resources, new ThemeConfig());

        Assert.True(resources.Contains("FenceSnapHintBrush"));
        Assert.True(resources.Contains("FenceSnapGuideBrush"));
    }
}
