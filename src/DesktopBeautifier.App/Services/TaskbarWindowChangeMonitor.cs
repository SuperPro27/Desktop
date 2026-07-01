using System.Runtime.InteropServices;
using System.Text;

namespace DesktopBeautifier.Services;

public sealed class TaskbarWindowChangeMonitor : IDisposable
{
    private const uint EventObjectCreate = 0x8000;
    private const uint EventObjectShow = 0x8002;
    private const int ObjIdWindow = 0;
    private const int ChildIdSelf = 0;
    private const uint WineventOutOfContext = 0x0000;
    private const uint WineventSkipOwnProcess = 0x0002;

    private readonly Action _onTaskbarChanged;
    private readonly TimeSpan _debounceDelay;
    private readonly WinEventDelegate _callback;
    private readonly object _gate = new();
    private System.Threading.Timer? _debounceTimer;
    private IntPtr _createHook;
    private IntPtr _showHook;
    private bool _disposed;

    public TaskbarWindowChangeMonitor(Action onTaskbarChanged)
        : this(onTaskbarChanged, TimeSpan.FromMilliseconds(500))
    {
    }

    public TaskbarWindowChangeMonitor(Action onTaskbarChanged, TimeSpan debounceDelay)
    {
        _onTaskbarChanged = onTaskbarChanged;
        _debounceDelay = debounceDelay;
        _callback = OnWinEvent;
    }

    public void Start()
    {
        if (_disposed || _createHook != IntPtr.Zero)
        {
            return;
        }

        _createHook = SetWinEventHook(
            EventObjectCreate,
            EventObjectCreate,
            IntPtr.Zero,
            _callback,
            0,
            0,
            WineventOutOfContext | WineventSkipOwnProcess);
        _showHook = SetWinEventHook(
            EventObjectShow,
            EventObjectShow,
            IntPtr.Zero,
            _callback,
            0,
            0,
            WineventOutOfContext | WineventSkipOwnProcess);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_createHook != IntPtr.Zero)
            {
                UnhookWinEvent(_createHook);
                _createHook = IntPtr.Zero;
            }

            if (_showHook != IntPtr.Zero)
            {
                UnhookWinEvent(_showHook);
                _showHook = IntPtr.Zero;
            }

            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
    }

    public static bool ShouldRefreshForWindowClass(string? className)
    {
        return TaskbarWindowFinder.IsTaskbarClassName(className ?? string.Empty);
    }

    internal static string GetWindowClassNameForTesting(IntPtr hwnd)
    {
        return GetWindowClassName(hwnd);
    }

    private void OnWinEvent(
        IntPtr hook,
        uint eventType,
        IntPtr hwnd,
        int objectId,
        int childId,
        uint eventThread,
        uint eventTime)
    {
        try
        {
            if (hwnd == IntPtr.Zero || objectId != ObjIdWindow || childId != ChildIdSelf)
            {
                return;
            }

            if (!ShouldRefreshForWindowClass(GetWindowClassName(hwnd)))
            {
                return;
            }

            ScheduleRefresh();
        }
        catch
        {
        }
    }

    private void ScheduleRefresh()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _debounceTimer ??= new System.Threading.Timer(_ => InvokeRefreshSafely(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _debounceTimer.Change(_debounceDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        var length = GetClassName(hwnd, buffer, buffer.Capacity);
        return length <= 0 ? string.Empty : buffer.ToString(0, length);
    }

    private void InvokeRefreshSafely()
    {
        try
        {
            _onTaskbarChanged();
        }
        catch
        {
        }
    }

    private delegate void WinEventDelegate(
        IntPtr hook,
        uint eventType,
        IntPtr hwnd,
        int objectId,
        int childId,
        uint eventThread,
        uint eventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr eventHookAssembly,
        WinEventDelegate eventProc,
        uint processId,
        uint threadId,
        uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);
}
