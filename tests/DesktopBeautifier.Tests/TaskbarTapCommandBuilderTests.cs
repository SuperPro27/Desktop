using DesktopBeautifier.Services;
using DesktopBeautifier.Services.Native;

namespace DesktopBeautifier.Tests;

public sealed class TaskbarTapCommandBuilderTests
{
    [Fact]
    public void CreateTransparentCommand_UsesClearWhenOpacityIsFullyTransparent()
    {
        var command = TaskbarTapCommandBuilder.CreateTransparentCommand(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "transparent",
            Color: "#00000000",
            Opacity: 1,
            ShowLine: true));

        Assert.Equal("clear stroke #3DFFFFFF line", command);
    }

    [Fact]
    public void CreateOpaqueCommand_UsesSolidColorAndLineStroke()
    {
        var command = TaskbarTapCommandBuilder.CreateOpaqueCommand(new ResolvedTaskbarAppearance(
            TaskbarStateKind.MaximizedWindow,
            Enabled: true,
            Mode: "opaque",
            Color: "#CC101215",
            Opacity: 0.9,
            ShowLine: true,
            StrokeOpacity: 0.34));

        Assert.Equal("solid #19101215 stroke #57FFFFFF line", command);
    }

    [Fact]
    public void CreateAcrylicLiteCommand_ClampsBlurAndLuminosity()
    {
        var command = TaskbarTapCommandBuilder.CreateAcrylicLiteCommand(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "acrylic-lite",
            Color: "#CC101215",
            Opacity: 0.72,
            ShowLine: true,
            BlurRadius: 160,
            LuminosityOpacity: 1.5,
            StrokeOpacity: 0.34));

        Assert.Equal("acrylic #A1101215 blur 100 lum 1 stroke #57FFFFFF line", command);
    }
}
