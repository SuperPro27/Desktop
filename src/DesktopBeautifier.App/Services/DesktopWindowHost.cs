using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DesktopBeautifier.Services;

public static class DesktopWindowHost
{
    private const int SwpNoSize = 0x0001;
    private const int SwpNoMove = 0x0002;
    private const int SwpNoActivate = 0x0010;
    private const int SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndBottom = new(1);
    private static readonly NativeMethods Native = new();

    public static bool TryAttachToDesktop(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var desktopHost = FindWorkerW() is { } workerW && workerW != IntPtr.Zero
            ? workerW
            : Native.FindWindow("Progman", null);
        if (desktopHost == IntPtr.Zero)
        {
            return false;
        }

        Native.SetParent(hwnd, desktopHost);
        Native.SetWindowPos(hwnd, HwndBottom, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
        return true;
    }

    private static IntPtr FindWorkerW()
    {
        var progman = Native.FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
        {
            Native.SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out _);
        }

        var result = IntPtr.Zero;
        Native.EnumWindows((topHandle, _) =>
        {
            var shellView = Native.FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView == IntPtr.Zero)
            {
                return true;
            }

            result = Native.FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
            return result == IntPtr.Zero;
        }, IntPtr.Zero);

        return result;
    }

    private sealed class NativeMethods
    {
        private readonly FindWindowProc _findWindow;
        private readonly FindWindowExProc _findWindowEx;
        private readonly EnumWindowsProc _enumWindows;
        private readonly SetParentProc _setParent;
        private readonly SetWindowPosProc _setWindowPos;
        private readonly SendMessageTimeoutProc _sendMessageTimeout;

        public NativeMethods()
        {
            var user32 = NativeLibrary.Load("user32.dll");
            _findWindow = GetExport<FindWindowProc>(user32, "FindWindowW");
            _findWindowEx = GetExport<FindWindowExProc>(user32, "FindWindowExW");
            _enumWindows = GetExport<EnumWindowsProc>(user32, "EnumWindows");
            _setParent = GetExport<SetParentProc>(user32, "SetParent");
            _setWindowPos = GetExport<SetWindowPosProc>(user32, "SetWindowPos");
            _sendMessageTimeout = GetExport<SendMessageTimeoutProc>(user32, "SendMessageTimeoutW");
        }

        public IntPtr FindWindow(string className, string? windowName)
        {
            return _findWindow(className, windowName);
        }

        public IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string? windowName)
        {
            return _findWindowEx(parent, childAfter, className, windowName);
        }

        public bool EnumWindows(EnumWindowsCallback callback, IntPtr lParam)
        {
            return _enumWindows(callback, lParam);
        }

        public IntPtr SetParent(IntPtr child, IntPtr newParent)
        {
            return _setParent(child, newParent);
        }

        public bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, int flags)
        {
            return _setWindowPos(hwnd, insertAfter, x, y, cx, cy, flags);
        }

        public IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result)
        {
            return _sendMessageTimeout(hwnd, message, wParam, lParam, flags, timeout, out result);
        }

        private static T GetExport<T>(IntPtr library, string name)
        {
            return Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode)]
        private delegate IntPtr FindWindowProc(string className, string? windowName);

        [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode)]
        private delegate IntPtr FindWindowExProc(IntPtr parent, IntPtr childAfter, string className, string? windowName);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate bool EnumWindowsProc(EnumWindowsCallback callback, IntPtr lParam);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate IntPtr SetParentProc(IntPtr child, IntPtr newParent);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate bool SetWindowPosProc(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, int flags);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate IntPtr SendMessageTimeoutProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool EnumWindowsCallback(IntPtr hwnd, IntPtr lParam);
}
