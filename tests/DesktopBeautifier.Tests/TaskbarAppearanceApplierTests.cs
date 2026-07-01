using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class TaskbarAppearanceApplierTests
{
    [Fact]
    public void IsTaskbarClassName_MatchesPrimaryAndSecondaryTaskbars()
    {
        Assert.True(TaskbarWindowFinder.IsTaskbarClassName("Shell_TrayWnd"));
        Assert.True(TaskbarWindowFinder.IsTaskbarClassName("Shell_SecondaryTrayWnd"));
        Assert.False(TaskbarWindowFinder.IsTaskbarClassName("Progman"));
    }

    [Fact]
    public void Apply_AppliesCurrentAppearanceToAllTaskbars()
    {
        var applied = new List<IntPtr>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11), new IntPtr(22)],
            (handle, _) =>
            {
                applied.Add(handle);
                return true;
            });

        var result = applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "transparent",
            Color: "#88223344",
            Opacity: 0.5));

        Assert.Equal(2, result.AttemptedCount);
        Assert.Equal(2, result.SuccessCount);
        Assert.Equal("transparent", result.AppliedMode);
        Assert.Equal([new IntPtr(11), new IntPtr(22)], applied);
    }

    [Fact]
    public void Apply_TransparentModePrefersTapBackend()
    {
        var commands = new List<string>();
        var legacyTouched = false;
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) =>
            {
                legacyTouched = true;
                return true;
            },
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        var result = applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "transparent",
            Color: "#00000000",
            Opacity: 1));

        Assert.Equal(["clear noline", "watchpid 1234"], commands);
        Assert.False(legacyTouched);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal("transparent", result.AppliedMode);
    }

    [Fact]
    public void Apply_TransparentModePassesTaskbarLinePreferenceToTapBackend()
    {
        var commands = new List<string>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) => true,
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "transparent",
            Color: "#00000000",
            Opacity: 1,
            ShowLine: true));

        Assert.Equal(["clear stroke #3DFFFFFF line", "watchpid 1234"], commands);
    }

    [Fact]
    public void Apply_TransparentModeUsesTintWhenTransparencyIsPartial()
    {
        var commands = new List<string>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) => true,
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "transparent",
            Color: "#F2F6FA",
            Opacity: 0.45,
            ShowLine: true));

        Assert.Equal(["solid #8CF2F6FA stroke #3D000000 line", "watchpid 1234"], commands);
    }

    [Fact]
    public void Apply_TransparentModeWithTransparentArgbColorUsesOpacityAsTintStrength()
    {
        var commands = new List<string>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) => true,
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "transparent",
            Color: "#00000000",
            Opacity: 0.45));

        Assert.Equal(["solid #8C000000 noline", "watchpid 1234"], commands);
    }

    [Fact]
    public void RestoreDefault_PrefersTapBackend()
    {
        var commands = new List<string>();
        var legacyTouched = false;
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) =>
            {
                legacyTouched = true;
                return true;
            },
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        var result = applier.RestoreDefault();

        Assert.Equal(["restore"], commands);
        Assert.False(legacyTouched);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal("normal", result.AppliedMode);
    }

    [Fact]
    public void Apply_OpaqueModePrefersTapSolidBackend()
    {
        var commands = new List<string>();
        var legacyTouched = false;
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) =>
            {
                legacyTouched = true;
                return true;
            },
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        var result = applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.MaximizedWindow,
            Enabled: true,
            Mode: "opaque",
            Color: "#CC101215",
            Opacity: 0.9));

        Assert.Equal(["solid #19101215 noline", "watchpid 1234"], commands);
        Assert.False(legacyTouched);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal("opaque", result.AppliedMode);
    }

    [Fact]
    public void Apply_AcrylicLiteModePrefersTapAcrylicBackend()
    {
        var commands = new List<string>();
        var legacyTouched = false;
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) =>
            {
                legacyTouched = true;
                return true;
            },
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        var result = applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "acrylic-lite",
            Color: "#CC101215",
            Opacity: 0.72,
            ShowLine: true,
            BlurRadius: 56,
            LuminosityOpacity: 0.42,
            StrokeOpacity: 0.34));

        Assert.Equal(["acrylic #6D101215 blur 56 lum 0.42 stroke #57FFFFFF line", "watchpid 1234"], commands);
        Assert.False(legacyTouched);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal("acrylic-lite", result.AppliedMode);
    }

    [Fact]
    public void Apply_AcrylicLiteModeAtFullTransparencyUsesClearBackend()
    {
        var commands = new List<string>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) => true,
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "acrylic-lite",
            Color: "#F2F6FA",
            Opacity: 1,
            ShowLine: true,
            StrokeOpacity: 0.8));

        Assert.Equal(["clear stroke #CC000000 line", "watchpid 1234"], commands);
    }

    [Fact]
    public void Apply_AcrylicLiteModeWithTransparentArgbColorUsesClearBackend()
    {
        var commands = new List<string>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) => true,
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "acrylic-lite",
            Color: "#00000000",
            Opacity: 0.89,
            ShowLine: true,
            LuminosityOpacity: 0.13,
            StrokeOpacity: 1));

        Assert.Equal(["clear stroke #FFFFFFFF line", "watchpid 1234"], commands);
    }

    [Fact]
    public void Apply_AcrylicLiteModeWithLightTintUsesDarkStroke()
    {
        var commands = new List<string>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) => true,
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "acrylic-lite",
            Color: "#F2F6FA",
            Opacity: 0.72,
            ShowLine: true,
            LuminosityOpacity: 0.42,
            StrokeOpacity: 0.8));

        Assert.Equal(["acrylic #6DF2F6FA blur 0 lum 0.42 stroke #CC000000 line", "watchpid 1234"], commands);
    }

    [Theory]
    [InlineData(0, "solid #FF101215 noline")]
    [InlineData(1, "solid #00101215 noline")]
    public void Apply_OpaqueModeTreatsOpacityValueAsTransparency(double transparency, string expectedCommand)
    {
        var commands = new List<string>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) => true,
            command =>
            {
                commands.Add(command);
                return true;
            },
            () => 1234);

        applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "opaque",
            Color: "#CC101215",
            Opacity: transparency));

        Assert.Equal([expectedCommand, "watchpid 1234"], commands);
    }

    [Fact]
    public void Apply_WhenTapWatchdogFails_KeepsSuccessfulTapAppearance()
    {
        var commands = new List<string>();
        var legacyTouched = false;
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(11)],
            (_, _) =>
            {
                legacyTouched = true;
                return true;
            },
            command =>
            {
                commands.Add(command);
                return command != "watchpid 1234";
            },
            () => 1234);

        var result = applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "transparent",
            Color: "#00000000",
            Opacity: 1));

        Assert.Equal(["clear noline", "watchpid 1234"], commands);
        Assert.False(legacyTouched);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal("transparent", result.AppliedMode);
    }

    [Fact]
    public void Apply_AcrylicLiteFallsBackToTransparentWhenNativeCallFails()
    {
        var attempts = new List<TaskbarAccentState>();
        var applier = new TaskbarAppearanceApplier(
            () => [new IntPtr(33)],
            (_, policy) =>
            {
                attempts.Add(policy.State);
                return policy.State != TaskbarAccentState.EnableAcrylicBlurBehind;
            });

        var result = applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "acrylic-lite",
            Color: "#88223344",
            Opacity: 0.5));

        Assert.Equal("transparent", result.AppliedMode);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(
            [TaskbarAccentState.EnableAcrylicBlurBehind, TaskbarAccentState.EnableTransparentGradient],
            attempts);
    }

    [Fact]
    public void Apply_WhenFinderReturnsNoTaskbars_DoesNotThrow()
    {
        var applier = new TaskbarAppearanceApplier(
            () => [],
            (_, _) => throw new InvalidOperationException("should not be called"));

        var result = applier.Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: true,
            Mode: "opaque",
            Color: "#FF111111",
            Opacity: 1));

        Assert.Equal(0, result.AttemptedCount);
        Assert.Equal(0, result.SuccessCount);
        Assert.Equal("opaque", result.AppliedMode);
    }

    [Fact]
    public void CreatePolicy_OpaqueModeUsesValueAsTransparency()
    {
        var policy = TaskbarAppearanceApplier.CreatePolicy("opaque", "#00112233", 1);

        var alpha = unchecked((uint)policy.GradientColor) >> 24;

        Assert.Equal(0u, alpha);
    }

    [Fact]
    public void CreatePolicy_TransparentModeUsesValueAsTransparency()
    {
        var policy = TaskbarAppearanceApplier.CreatePolicy("transparent", "#00112233", 1);

        var alpha = unchecked((uint)policy.GradientColor) >> 24;

        Assert.Equal(0u, alpha);
    }
}
