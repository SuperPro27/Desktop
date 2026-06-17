using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopBeautifier.Services;

public enum DesktopWindowPlacementMode
{
    None,
    DesktopTopmost,
    BehindForegroundApplication
}

public sealed class DesktopWindowLayer
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndBottom = new(1);
    private const int SwpNoActivate = 0x0010;
    private const int SwpShowWindow = 0x0040;
    private const int SwpFrameChanged = 0x0020;
    private const int SwRestore = 9;
    private const int SwShowNoActivate = 4;
    private static readonly nint WsChild = 0x40000000;
    private static readonly nint WsExAppWindow = 0x00040000;
    private static readonly nint WsExToolWindow = 0x00000080;

    public bool AttachToDesktop(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var style = GetWindowLongPtr(hwnd, GwlStyle);
        var originalExtendedStyle = GetWindowLongPtr(hwnd, GwlExStyle);
        SetWindowLongPtr(hwnd, GwlStyle, ToDesktopLayerStyle(style));
        SetWindowLongPtr(hwnd, GwlExStyle, ToDesktopLayerExtendedStyle(originalExtendedStyle));
        return ApplyPlacementForForeground(window);
    }

    public bool PlaceBehindForegroundApplication(Window window)
    {
        return ApplyPlacementForForeground(window);
    }

    public bool BringAboveDesktop(Window window)
    {
        window.Topmost = true;
        return SetWindowPosition(window, HwndTopmost);
    }

    public static nint ToDesktopLayerStyle(nint style)
    {
        return style & ~WsChild;
    }

    public static nint ToDesktopLayerExtendedStyle(nint style)
    {
        return (style & ~WsExAppWindow) | WsExToolWindow;
    }

    public static DesktopWindowPlacementMode GetPlacementMode(
        IntPtr ownHwnd,
        IntPtr foregroundHwnd,
        bool isShellForeground)
    {
        if (foregroundHwnd == ownHwnd)
        {
            return DesktopWindowPlacementMode.None;
        }

        if (foregroundHwnd == IntPtr.Zero || isShellForeground)
        {
            return DesktopWindowPlacementMode.DesktopTopmost;
        }

        return DesktopWindowPlacementMode.BehindForegroundApplication;
    }

    private bool SetWindowPosition(Window window, IntPtr insertAfter)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var source = PresentationSource.FromVisual(window);
        var transform = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var x = (int)Math.Round(window.Left * transform.M11);
        var y = (int)Math.Round(window.Top * transform.M22);
        var width = (int)Math.Round(window.Width * transform.M11);
        var height = (int)Math.Round(window.Height * transform.M22);

        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, SwRestore);
        }
        else
        {
            ShowWindow(hwnd, SwShowNoActivate);
        }

        return SetWindowPos(
            hwnd,
            insertAfter,
            x,
            y,
            width,
            height,
            SwpNoActivate | SwpShowWindow | SwpFrameChanged);
    }

    private bool ApplyPlacementForForeground(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var foreground = GetForegroundWindow();
        var placement = GetPlacementMode(hwnd, foreground, IsShellForegroundWindow(foreground));
        if (placement == DesktopWindowPlacementMode.None)
        {
            return true;
        }

        if (placement == DesktopWindowPlacementMode.DesktopTopmost)
        {
            window.Topmost = true;
            return SetWindowPosition(window, HwndTopmost);
        }

        window.Topmost = false;
        return true;
    }

    private static IntPtr FindDesktopHost()
    {
        var progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero && HasShellView(progman))
        {
            return progman;
        }

        var desktopHost = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (GetWindowClassName(hwnd) == "WorkerW" && HasShellView(hwnd))
            {
                desktopHost = hwnd;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return desktopHost != IntPtr.Zero ? desktopHost : progman;
    }

    private static bool IsShellForegroundWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var className = GetWindowClassName(hwnd);
        return className is "Progman" or "WorkerW" or "Shell_TrayWnd" ||
            HasShellView(hwnd);
    }

    private static bool HasShellView(IntPtr hwnd)
    {
        return FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero;
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var builder = new StringBuilder(256);
        return GetClassName(hwnd, builder, builder.Capacity) > 0 ? builder.ToString() : string.Empty;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(IntPtr hWnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string className, string? windowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        int uFlags);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

}
