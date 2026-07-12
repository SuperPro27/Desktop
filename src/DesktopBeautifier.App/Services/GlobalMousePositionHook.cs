using System.Runtime.InteropServices;

namespace DesktopBeautifier.Services;

public sealed class GlobalMousePositionHook : IDisposable
{
    private const int WhMouseLl = 14;
    private const int WmMouseMove = 0x0200;
    private const int WmLButtonDown = 0x0201;
    private const int WmRButtonDown = 0x0204;
    private const int WmMButtonDown = 0x0207;
    private const int WmMouseWheel = 0x020A;
    private const int WmXButtonDown = 0x020B;

    private readonly HookProc _hookProc;
    private readonly Action<int, int> _onPositionChanged;
    private IntPtr _hook;

    private GlobalMousePositionHook(Action<int, int> onPositionChanged)
    {
        _onPositionChanged = onPositionChanged;
        _hookProc = OnHook;
        _hook = SetWindowsHookEx(WhMouseLl, _hookProc, GetModuleHandle(null), 0);
    }

    public static GlobalMousePositionHook Start(Action<int, int> onPositionChanged)
    {
        return new GlobalMousePositionHook(onPositionChanged);
    }

    public bool IsInstalled => _hook != IntPtr.Zero;

    public void Dispose()
    {
        if (_hook == IntPtr.Zero)
        {
            return;
        }

        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && IsRelevantMessage(wParam.ToInt32()))
        {
            var info = Marshal.PtrToStructure<MouseHookStruct>(lParam);
            _onPositionChanged(info.Point.X, info.Point.Y);
        }

        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private static bool IsRelevantMessage(int message)
    {
        return message is WmMouseMove or WmLButtonDown or WmRButtonDown or
            WmMButtonDown or WmMouseWheel or WmXButtonDown;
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
    private static extern IntPtr SetWindowsHookEx(
        int hookId,
        HookProc callback,
        IntPtr instance,
        uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
