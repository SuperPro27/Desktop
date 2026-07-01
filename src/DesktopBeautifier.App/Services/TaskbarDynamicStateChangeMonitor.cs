using System.Runtime.InteropServices;

namespace DesktopBeautifier.Services;

public sealed class TaskbarDynamicStateChangeMonitor : IDisposable
{
    public const uint EventSystemForeground = 0x0003;
    public const uint EventObjectDestroy = 0x8001;
    public const uint EventObjectShow = 0x8002;
    public const uint EventObjectHide = 0x8003;
    public const int ObjIdWindow = 0;
    public const int ChildIdSelf = 0;

    private const uint WineventOutOfContext = 0x0000;
    private const uint WineventSkipOwnProcess = 0x0002;

    private readonly Action _onDynamicStateChanged;
    private readonly TimeSpan _debounceDelay;
    private readonly WinEventDelegate _callback;
    private readonly List<IntPtr> _hooks = [];
    private readonly object _gate = new();
    private System.Threading.Timer? _debounceTimer;
    private bool _disposed;

    public TaskbarDynamicStateChangeMonitor(Action onDynamicStateChanged)
        : this(onDynamicStateChanged, TimeSpan.FromMilliseconds(120))
    {
    }

    public TaskbarDynamicStateChangeMonitor(Action onDynamicStateChanged, TimeSpan debounceDelay)
    {
        _onDynamicStateChanged = onDynamicStateChanged;
        _debounceDelay = debounceDelay;
        _callback = OnWinEvent;
    }

    public void Start()
    {
        if (_disposed || _hooks.Count > 0)
        {
            return;
        }

        AddHook(EventSystemForeground);
        AddHook(EventObjectShow);
        AddHook(EventObjectHide);
        AddHook(EventObjectDestroy);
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
            foreach (var hook in _hooks)
            {
                if (hook != IntPtr.Zero)
                {
                    UnhookWinEvent(hook);
                }
            }

            _hooks.Clear();
            _debounceTimer?.Dispose();
            _debounceTimer = null;
        }
    }

    public static bool ShouldRefreshForEvent(uint eventType, int objectId, int childId)
    {
        if (eventType == EventSystemForeground)
        {
            return true;
        }

        return eventType is EventObjectShow or EventObjectHide or EventObjectDestroy
            && objectId == ObjIdWindow
            && childId == ChildIdSelf;
    }

    private void AddHook(uint eventType)
    {
        var hook = SetWinEventHook(
            eventType,
            eventType,
            IntPtr.Zero,
            _callback,
            0,
            0,
            WineventOutOfContext | WineventSkipOwnProcess);
        if (hook != IntPtr.Zero)
        {
            _hooks.Add(hook);
        }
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
            if (ShouldRefreshForEvent(eventType, objectId, childId))
            {
                ScheduleRefresh();
            }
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

    private void InvokeRefreshSafely()
    {
        try
        {
            _onDynamicStateChanged();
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
}
