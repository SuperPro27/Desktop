using System.Runtime.InteropServices;

namespace DesktopBeautifier.Services;

public sealed class GlobalMouseUpHook : IDisposable
{
    private const int WhMouseLl = 14;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;
    private const int WmMouseMove = 0x0200;
    private const int MinimumDragDistance = 4;
    private readonly HookProc _hookProc;
    private readonly Action<int, int> _onMouseUp;
    private readonly Action<int, int>? _onMouseDown;
    private readonly Action<int, int>? _onDragStarted;
    private IntPtr _hook;
    private MousePoint? _leftButtonDownPoint;
    private bool _dragStartedRaised;

    private GlobalMouseUpHook(
        Action<int, int> onMouseUp,
        Action<int, int>? onMouseDown = null,
        Action<int, int>? onDragStarted = null)
    {
        _onMouseUp = onMouseUp;
        _onMouseDown = onMouseDown;
        _onDragStarted = onDragStarted;
        _hookProc = OnHook;
        _hook = SetWindowsHookEx(WhMouseLl, _hookProc, GetModuleHandle(null), 0);
    }

    public static GlobalMouseUpHook Start(Action<int, int> onMouseUp) => new(onMouseUp);

    public static GlobalMouseUpHook Start(Action<int, int> onMouseDown, Action<int, int> onMouseUp) =>
        new(onMouseUp, onMouseDown);

    public static GlobalMouseUpHook Start(
        Action<int, int> onMouseDown,
        Action<int, int> onDragStarted,
        Action<int, int> onMouseUp) =>
        new(onMouseUp, onMouseDown, onDragStarted);

    public bool IsInstalled => _hook != IntPtr.Zero;

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    private IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && wParam.ToInt32() == WmLButtonDown)
        {
            _leftButtonDownPoint = Marshal.PtrToStructure<MouseHookStruct>(lParam).Point;
            _dragStartedRaised = false;
            _onMouseDown?.Invoke(_leftButtonDownPoint.Value.X, _leftButtonDownPoint.Value.Y);
        }
        else if (code >= 0 && wParam.ToInt32() == WmMouseMove &&
            !_dragStartedRaised && _leftButtonDownPoint is { } dragStart)
        {
            var info = Marshal.PtrToStructure<MouseHookStruct>(lParam);
            if (Math.Abs(info.Point.X - dragStart.X) >= MinimumDragDistance ||
                Math.Abs(info.Point.Y - dragStart.Y) >= MinimumDragDistance)
            {
                _dragStartedRaised = true;
                _onDragStarted?.Invoke(info.Point.X, info.Point.Y);
            }
        }
        else if (code >= 0 && wParam.ToInt32() == WmLButtonUp)
        {
            var info = Marshal.PtrToStructure<MouseHookStruct>(lParam);
            if (_leftButtonDownPoint is { } start &&
                (Math.Abs(info.Point.X - start.X) >= MinimumDragDistance ||
                 Math.Abs(info.Point.Y - start.Y) >= MinimumDragDistance))
            {
                _onMouseUp(info.Point.X, info.Point.Y);
            }

            _leftButtonDownPoint = null;
            _dragStartedRaised = false;
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct MouseHookStruct
    {
        public readonly MousePoint Point;
        public readonly int MouseData;
        public readonly int Flags;
        public readonly int Time;
        public readonly IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct MousePoint
    {
        public readonly int X;
        public readonly int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int hookId, HookProc callback, IntPtr instance, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
