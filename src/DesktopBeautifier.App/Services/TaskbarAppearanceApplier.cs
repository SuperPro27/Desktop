using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DesktopBeautifier.Services;

public enum TaskbarAccentState
{
    Disabled = 0,
    EnableGradient = 1,
    EnableTransparentGradient = 2,
    EnableBlurBehind = 3,
    EnableAcrylicBlurBehind = 4
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct TaskbarAccentPolicy
{
    public TaskbarAccentPolicy(TaskbarAccentState state, int flags, int gradientColor, int animationId)
    {
        State = state;
        Flags = flags;
        GradientColor = gradientColor;
        AnimationId = animationId;
    }

    public readonly TaskbarAccentState State;
    public readonly int Flags;
    public readonly int GradientColor;
    public readonly int AnimationId;
}

public sealed record TaskbarApplyResult(
    int AttemptedCount,
    int SuccessCount,
    string RequestedMode,
    string AppliedMode);

public sealed class TaskbarAppearanceApplier
{
    private readonly Func<IReadOnlyList<IntPtr>> _findTaskbars;
    private readonly Func<IntPtr, TaskbarAccentPolicy, bool> _applyNative;
    private readonly Func<string, bool>? _runTapCommand;
    private readonly Func<int> _getProcessId;

    public TaskbarAppearanceApplier()
        : this(new TaskbarWindowFinder().FindTaskbars, TrySetWindowComposition, TryRunTapCommand)
    {
    }

    public TaskbarAppearanceApplier(
        Func<IReadOnlyList<IntPtr>> findTaskbars,
        Func<IntPtr, TaskbarAccentPolicy, bool> applyNative,
        Func<string, bool>? runTapCommand = null,
        Func<int>? getProcessId = null)
    {
        _findTaskbars = findTaskbars;
        _applyNative = applyNative;
        _runTapCommand = runTapCommand;
        _getProcessId = getProcessId ?? (() => Environment.ProcessId);
    }

    public TaskbarApplyResult Apply(ResolvedTaskbarAppearance appearance)
    {
        var requestedMode = TaskbarStateResolver.NormalizeMode(appearance.Enabled ? appearance.Mode : "normal");
        if (string.Equals(requestedMode, "transparent", StringComparison.Ordinal)
            && TryApplyTapCommandWithWatchdog(CreateTransparentTapCommand(appearance)))
        {
            return new TaskbarApplyResult(1, 1, requestedMode, "transparent");
        }

        if (string.Equals(requestedMode, "opaque", StringComparison.Ordinal)
            && TryApplyTapCommandWithWatchdog(WithTaskbarLineAndStroke(
                $"solid {ToTapColor(appearance.Color, appearance.Opacity)}",
                appearance.ShowLine,
                appearance.Color,
                appearance.StrokeOpacity)))
        {
            return new TaskbarApplyResult(1, 1, requestedMode, "opaque");
        }

        if (string.Equals(requestedMode, "acrylic-lite", StringComparison.Ordinal)
            && TryApplyTapCommandWithWatchdog(CreateAcrylicTapCommand(appearance)))
        {
            return new TaskbarApplyResult(1, 1, requestedMode, "acrylic-lite");
        }

        var handles = SafeFindTaskbars();
        if (handles.Count == 0)
        {
            return new TaskbarApplyResult(0, 0, requestedMode, requestedMode);
        }

        var policy = CreatePolicy(requestedMode, appearance.Color, appearance.Opacity);
        var successCount = ApplyPolicy(handles, policy);
        if (successCount == handles.Count || !string.Equals(requestedMode, "acrylic-lite", StringComparison.Ordinal))
        {
            return new TaskbarApplyResult(handles.Count, successCount, requestedMode, requestedMode);
        }

        var fallbackPolicy = CreatePolicy("transparent", appearance.Color, appearance.Opacity);
        var fallbackSuccessCount = ApplyPolicy(handles, fallbackPolicy);
        return new TaskbarApplyResult(handles.Count, fallbackSuccessCount, requestedMode, "transparent");
    }

    public TaskbarApplyResult RestoreDefault()
    {
        if (TryApplyTapCommand("restore"))
        {
            return new TaskbarApplyResult(1, 1, "normal", "normal");
        }

        return Apply(new ResolvedTaskbarAppearance(
            TaskbarStateKind.Default,
            Enabled: false,
            Mode: "normal",
            Color: "#00000000",
            Opacity: 1));
    }

    private IReadOnlyList<IntPtr> SafeFindTaskbars()
    {
        try
        {
            return _findTaskbars();
        }
        catch
        {
            return [];
        }
    }

    private int ApplyPolicy(IReadOnlyList<IntPtr> handles, TaskbarAccentPolicy policy)
    {
        var successCount = 0;
        foreach (var handle in handles)
        {
            try
            {
                if (_applyNative(handle, policy))
                {
                    successCount++;
                }
            }
            catch
            {
            }
        }

        return successCount;
    }

    private bool TryApplyTapCommand(string command)
    {
        if (_runTapCommand is null)
        {
            return false;
        }

        try
        {
            return _runTapCommand(command);
        }
        catch
        {
            return false;
        }
    }

    private bool TryApplyTapCommandWithWatchdog(string command)
    {
        if (!TryApplyTapCommand(command))
        {
            return false;
        }

        TryApplyTapCommand(FormattableString.Invariant($"watchpid {_getProcessId()}"));
        return true;
    }

    private static string WithTaskbarLine(string command, bool showLine)
    {
        return $"{command} {(showLine ? "line" : "noline")}";
    }

    private static string CreateTransparentTapCommand(ResolvedTaskbarAppearance appearance)
    {
        return appearance.Opacity >= 0.995
            ? WithTaskbarLineAndStroke("clear", appearance.ShowLine, appearance.Color, appearance.StrokeOpacity)
            : WithTaskbarLineAndStroke(
                $"solid {ToTapColor(appearance.Color, appearance.Opacity)}",
                appearance.ShowLine,
                appearance.Color,
                appearance.StrokeOpacity);
    }

    private static string WithTaskbarLineAndStroke(string command, bool showLine, string color, double strokeOpacity)
    {
        return showLine
            ? $"{command} stroke {ToStrokeTapColor(color, strokeOpacity)} line"
            : $"{command} noline";
    }

    private static string CreateAcrylicTapCommand(ResolvedTaskbarAppearance appearance)
    {
        var blurRadius = Math.Clamp(appearance.BlurRadius, 0, 100);
        var luminosityOpacity = Math.Clamp(appearance.LuminosityOpacity, 0, 1);
        var strokeColor = ToStrokeTapColor(appearance.Color, appearance.StrokeOpacity);
        if (appearance.Opacity >= 0.995 || HasTransparentAlpha(appearance.Color))
        {
            return WithTaskbarLineAndStroke("clear", appearance.ShowLine, appearance.Color, appearance.StrokeOpacity);
        }

        return WithTaskbarLine(
            FormattableString.Invariant($"acrylic {ToTapColor(appearance.Color, appearance.Opacity, 1 + luminosityOpacity * 1.25)} blur {blurRadius:0} lum {luminosityOpacity:0.##} stroke {strokeColor}"),
            appearance.ShowLine);
    }

    public static TaskbarAccentPolicy CreatePolicy(string mode, string color, double opacity)
    {
        var normalizedMode = TaskbarStateResolver.NormalizeMode(mode);
        var state = normalizedMode switch
        {
            "opaque" => TaskbarAccentState.EnableGradient,
            "transparent" => TaskbarAccentState.EnableTransparentGradient,
            "acrylic-lite" => TaskbarAccentState.EnableAcrylicBlurBehind,
            _ => TaskbarAccentState.Disabled
        };

        return new TaskbarAccentPolicy(
            state,
            flags: state == TaskbarAccentState.EnableAcrylicBlurBehind ? 2 : 0,
            gradientColor: ToAccentGradientColor(color, ResolveAccentAlphaAmount(state, opacity)),
            animationId: 0);
    }

    private static double ResolveAccentAlphaAmount(TaskbarAccentState state, double value)
    {
        return state is TaskbarAccentState.EnableGradient
            or TaskbarAccentState.EnableTransparentGradient
            or TaskbarAccentState.EnableAcrylicBlurBehind
            ? ToAlphaFromTransparency(value)
            : Math.Clamp(value, 0, 1);
    }

    private static double ToAlphaFromTransparency(double transparency)
    {
        return 1 - Math.Clamp(transparency, 0, 1);
    }

    private static int ToAccentGradientColor(string color, double alphaAmount)
    {
        var trimmed = color.Trim().TrimStart('#');
        byte alpha = (byte)Math.Round(Math.Clamp(alphaAmount, 0, 1) * 255);
        byte red = 0;
        byte green = 0;
        byte blue = 0;

        if (trimmed.Length == 8
            && byte.TryParse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedRed)
            && byte.TryParse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedGreen)
            && byte.TryParse(trimmed.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedBlue))
        {
            red = parsedRed;
            green = parsedGreen;
            blue = parsedBlue;
        }
        else if (trimmed.Length == 6
            && byte.TryParse(trimmed[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedRed)
            && byte.TryParse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedGreen)
            && byte.TryParse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedBlue))
        {
            red = parsedRed;
            green = parsedGreen;
            blue = parsedBlue;
        }

        return unchecked((int)((uint)alpha << 24 | (uint)blue << 16 | (uint)green << 8 | red));
    }

    private static string ToTapColor(string color, double opacity)
    {
        return ToTapColor(color, opacity, 1);
    }

    private static string ToTapColor(string color, double opacity, double alphaMultiplier)
    {
        var trimmed = color.Trim().TrimStart('#');
        byte red = 0;
        byte green = 0;
        byte blue = 0;

        if (trimmed.Length == 8
            && byte.TryParse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedRed)
            && byte.TryParse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedGreen)
            && byte.TryParse(trimmed.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedBlue))
        {
            red = parsedRed;
            green = parsedGreen;
            blue = parsedBlue;
        }
        else if (trimmed.Length == 6
            && byte.TryParse(trimmed[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedRed)
            && byte.TryParse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedGreen)
            && byte.TryParse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedBlue))
        {
            red = parsedRed;
            green = parsedGreen;
            blue = parsedBlue;
        }

        var alpha = (byte)Math.Round(Math.Clamp(ToAlphaFromTransparency(opacity) * alphaMultiplier, 0, 1) * 255);
        return FormattableString.Invariant($"#{alpha:X2}{red:X2}{green:X2}{blue:X2}");
    }

    private static string ToStrokeTapColor(string color, double opacity)
    {
        var alpha = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255);
        return IsLightColor(color)
            ? FormattableString.Invariant($"#{alpha:X2}000000")
            : FormattableString.Invariant($"#{alpha:X2}FFFFFF");
    }

    private static bool IsLightColor(string color)
    {
        var (_, red, green, blue) = ParseColor(color);
        var luminance = (0.2126 * red + 0.7152 * green + 0.0722 * blue) / 255;
        return luminance >= 0.58;
    }

    private static bool HasTransparentAlpha(string color)
    {
        var trimmed = color.Trim().TrimStart('#');
        return trimmed.Length == 8
            && byte.TryParse(trimmed[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var alpha)
            && alpha == 0;
    }

    private static (byte Alpha, byte Red, byte Green, byte Blue) ParseColor(string color)
    {
        var trimmed = color.Trim().TrimStart('#');
        byte alpha = 0;
        byte red = 0;
        byte green = 0;
        byte blue = 0;

        if (trimmed.Length == 8
            && byte.TryParse(trimmed[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedAlpha)
            && byte.TryParse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedRed)
            && byte.TryParse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedGreen)
            && byte.TryParse(trimmed.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedBlue))
        {
            alpha = parsedAlpha;
            red = parsedRed;
            green = parsedGreen;
            blue = parsedBlue;
        }
        else if (trimmed.Length == 6
            && byte.TryParse(trimmed[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedRed)
            && byte.TryParse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedGreen)
            && byte.TryParse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedBlue))
        {
            red = parsedRed;
            green = parsedGreen;
            blue = parsedBlue;
        }

        return (alpha, red, green, blue);
    }

    private static bool TrySetWindowComposition(IntPtr handle, TaskbarAccentPolicy policy)
    {
        var data = new WindowCompositionAttributeData
        {
            Attribute = WindowCompositionAttribute.AccentPolicy,
            SizeOfData = Marshal.SizeOf<TaskbarAccentPolicy>()
        };

        var pointer = IntPtr.Zero;
        try
        {
            pointer = Marshal.AllocHGlobal(data.SizeOfData);
            Marshal.StructureToPtr(policy, pointer, fDeleteOld: false);
            data.Data = pointer;
            return SetWindowCompositionAttribute(handle, ref data);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (pointer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(pointer);
            }
        }
    }

    private static bool TryRunTapCommand(string command)
    {
        var hostPath = Path.Combine(AppContext.BaseDirectory, "native", "TaskbarTapHost.exe");
        if (!File.Exists(hostPath))
        {
            return false;
        }

        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = hostPath,
                Arguments = command,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };

            if (!process.Start())
            {
                return false;
            }

            if (!process.WaitForExit(45000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                }

                return false;
            }

            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private enum WindowCompositionAttribute
    {
        AccentPolicy = 19
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public WindowCompositionAttribute Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowCompositionAttribute(IntPtr hWnd, ref WindowCompositionAttributeData data);
}
