using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopBeautifier.Services;

public sealed record TaskbarWindowSnapshot(
    bool IsVisible,
    bool IsMaximized,
    string ClassName,
    string ProcessName);

public sealed class TaskbarStateDetector
{
    private const int ShowMaximized = 3;

    public TaskbarDynamicState Detect()
    {
        var foreground = GetForegroundWindow();
        var foregroundSnapshot = CreateSnapshot(foreground);
        var windows = EnumerateTopLevelWindows();

        return DetectFromWindows(
            foregroundSnapshot,
            windows,
            IsBatterySaverEnabled());
    }

    public static TaskbarDynamicState DetectFromWindows(
        TaskbarWindowSnapshot foreground,
        IReadOnlyList<TaskbarWindowSnapshot> windows,
        bool isBatterySaver)
    {
        var hasVisibleWindow = IsVisibleApplicationWindow(foreground);
        var visibleWindows = windows.Where(window => window.IsVisible).ToList();
        return new TaskbarDynamicState(
            HasVisibleWindow: hasVisibleWindow,
            HasMaximizedWindow: hasVisibleWindow && foreground.IsMaximized,
            IsStartOpened: visibleWindows.Any(IsStartOpened),
            IsSearchOpened: visibleWindows.Any(IsSearchOpened),
            IsTaskViewOpened: visibleWindows.Any(IsTaskViewOpened),
            IsBatterySaver: isBatterySaver);
    }

    private static bool IsVisibleApplicationWindow(TaskbarWindowSnapshot window)
    {
        if (!window.IsVisible)
        {
            return false;
        }

        if (TaskbarWindowFinder.IsTaskbarClassName(window.ClassName))
        {
            return false;
        }

        if (string.Equals(window.ProcessName, "DesktopBeautifier", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !string.Equals(window.ClassName, "Progman", StringComparison.Ordinal)
            && !string.Equals(window.ClassName, "WorkerW", StringComparison.Ordinal)
            && !string.Equals(window.ClassName, "Shell_TrayWnd", StringComparison.Ordinal);
    }

    private static bool IsWindowMaximized(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        var placement = new WindowPlacement
        {
            Length = Marshal.SizeOf<WindowPlacement>()
        };

        return GetWindowPlacement(handle, ref placement)
            && placement.ShowCmd == ShowMaximized;
    }

    private static bool IsStartOpened(TaskbarWindowSnapshot window)
    {
        return Contains(window.ProcessName, "StartMenuExperienceHost")
            || Contains(window.ProcessName, "Start")
            || Contains(window.ClassName, "Start");
    }

    private static bool IsSearchOpened(TaskbarWindowSnapshot window)
    {
        return Contains(window.ProcessName, "SearchHost")
            || Contains(window.ProcessName, "SearchApp")
            || Contains(window.ClassName, "Search");
    }

    private static bool IsTaskViewOpened(TaskbarWindowSnapshot window)
    {
        return Contains(window.ClassName, "MultitaskingViewFrame")
            || Contains(window.ClassName, "TaskView")
            || Contains(window.ProcessName, "TaskSwitcher");
    }

    private static bool IsBatterySaverEnabled()
    {
        return GetSystemPowerStatus(out var status) && status.SystemStatusFlag == 1;
    }

    private static string GetWindowClassName(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(256);
        return GetClassName(handle, builder, builder.Capacity) > 0
            ? builder.ToString()
            : string.Empty;
    }

    private static TaskbarWindowSnapshot CreateSnapshot(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return new TaskbarWindowSnapshot(false, false, string.Empty, string.Empty);
        }

        return new TaskbarWindowSnapshot(
            IsWindowVisible(handle),
            IsWindowMaximized(handle),
            GetWindowClassName(handle),
            GetProcessName(handle));
    }

    private static IReadOnlyList<TaskbarWindowSnapshot> EnumerateTopLevelWindows()
    {
        var windows = new List<TaskbarWindowSnapshot>();
        EnumWindows((handle, _) =>
        {
            windows.Add(CreateSnapshot(handle));
            return true;
        }, IntPtr.Zero);

        return windows;
    }

    private static string GetProcessName(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return string.Empty;
        }

        try
        {
            _ = GetWindowThreadProcessId(handle, out var processId);
            return processId == 0
                ? string.Empty
                : Process.GetProcessById((int)processId).ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool Contains(string source, string value)
    {
        return source.Contains(value, StringComparison.OrdinalIgnoreCase);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPlacement
    {
        public int Length;
        public int Flags;
        public int ShowCmd;
        public System.Drawing.Point MinPosition;
        public System.Drawing.Point MaxPosition;
        public System.Drawing.Rectangle NormalPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowPlacement(IntPtr hWnd, ref WindowPlacement lpwndpl);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr extraData);
}
