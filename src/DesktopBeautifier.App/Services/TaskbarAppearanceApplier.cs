using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DesktopBeautifier.Services.Native;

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
            && TryApplyTapCommandWithWatchdog(TaskbarTapCommandBuilder.CreateTransparentCommand(appearance)))
        {
            return new TaskbarApplyResult(1, 1, requestedMode, "transparent");
        }

        if (string.Equals(requestedMode, "opaque", StringComparison.Ordinal)
            && TryApplyTapCommandWithWatchdog(TaskbarTapCommandBuilder.CreateOpaqueCommand(appearance)))
        {
            return new TaskbarApplyResult(1, 1, requestedMode, "opaque");
        }

        if (string.Equals(requestedMode, "acrylic-lite", StringComparison.Ordinal)
            && TryApplyTapCommandWithWatchdog(TaskbarTapCommandBuilder.CreateAcrylicLiteCommand(appearance)))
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
            var task = Task.Run(() =>
            {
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
            });

            if (task.Wait(500))
            {
                return task.Result;
            }

            return true;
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
