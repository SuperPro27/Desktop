using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopBeautifier.Services;

public readonly record struct DesktopHostCandidate(
    IntPtr Hwnd,
    string ClassName,
    bool HasShellView,
    bool IsDrawableWorker);

public readonly record struct DesktopChildPlacement(int X, int Y, int Width, int Height);

public enum DesktopLayerPlacementMode
{
    KeepCurrentZOrder,
    BringToDesktopLayer,
    PlaceBehindForegroundApplication,
    PlaceBehindPreviousApplication
}

public readonly record struct DesktopLayerPlacementDecision(
    DesktopLayerPlacementMode Mode,
    IntPtr InsertAfter);

public sealed class DesktopWindowLayer
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const int GwHwndPrev = 3;
    private static readonly IntPtr HwndTop = new(0);
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNoTopmost = new(-2);
    private const int SwpNoActivate = 0x0010;
    private const int SwpShowWindow = 0x0040;
    private const int SwpFrameChanged = 0x0020;
    private const int SwpNoZOrder = 0x0004;
    private const int SwpNoOwnerZOrder = 0x0200;
    private const int SwRestore = 9;
    private const int SwShowNoActivate = 4;
    private const int WmSpawnWorkerW = 0x052C;
    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;
    private const int GaRoot = 2;
    private const int SmtoNormal = 0x0000;
    private static readonly nint WsChild = 0x40000000;
    private static readonly nint WsVisible = 0x10000000;
    private static readonly nint WsPopup = unchecked((nint)0x80000000);
    private static readonly nint WsExAppWindow = 0x00040000;
    private static readonly nint WsExTopmost = 0x00000008;
    private static readonly nint WsExToolWindow = 0x00000080;
    private static readonly nint WsExNoActivate = 0x08000000;

    public string LastStatus { get; private set; } = "Desktop layer has not attached yet.";
    private bool _mouseActivateHookInstalled;
    private IntPtr _lastApplicationForegroundHwnd;

    public bool AttachToDesktop(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            LastStatus = "Desktop host attach skipped: main HWND is zero.";
            return false;
        }

        var style = GetWindowLongPtr(hwnd, GwlStyle);
        var extendedStyle = GetWindowLongPtr(hwnd, GwlExStyle);
        SetWindowLongPtr(hwnd, GwlStyle, ToDesktopLayerStyle(style));
        SetWindowLongPtr(hwnd, GwlExStyle, ToDesktopLayerExtendedStyle(extendedStyle));
        window.Topmost = false;
        InstallMouseActivateHook(hwnd);

        if ((style & WsChild) == WsChild)
        {
            SetParent(hwnd, IntPtr.Zero);
            var restoredStyle = GetWindowLongPtr(hwnd, GwlStyle);
            if ((restoredStyle & WsChild) == WsChild)
            {
                LastStatus = $"Desktop layer attach failed: SetParent did not restore top-level hwnd={FormatHwnd(hwnd)}.";
                return false;
            }
        }

        var positioned = SetWindowPosition(window);
        LastStatus = positioned
            ? $"Desktop layer attached: hwnd={FormatHwnd(hwnd)}, parent=none, rect={DescribeRect(hwnd)}, foreground={DescribeWindow(GetForegroundWindow())}."
            : $"Desktop layer attach failed: SetWindowPos failed, hwnd={FormatHwnd(hwnd)}.";
        return positioned;
    }

    public bool ReattachIfNeeded(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            LastStatus = "Desktop layer health check skipped: main HWND is zero.";
            return false;
        }

        var positioned = SetWindowPosition(window);
        LastStatus = positioned
            ? $"Desktop layer health check ok: hwnd={FormatHwnd(hwnd)}, parent=none, rect={DescribeRect(hwnd)}, foreground={DescribeWindow(GetForegroundWindow())}."
            : $"Desktop layer health check failed: SetWindowPos failed, hwnd={FormatHwnd(hwnd)}.";
        return positioned;
    }

    public IntPtr GetCurrentForegroundWindow()
    {
        var foreground = GetForegroundWindow();
        return foreground == IntPtr.Zero ? IntPtr.Zero : GetAncestor(foreground, GaRoot);
    }

    public bool BringAboveDesktop(Window window)
    {
        window.Topmost = true;
        return SetWindowPosition(window, HwndTopmost);
    }

    public bool DemoteBehindForegroundApplication(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var foreground = GetCurrentForegroundWindow();
        var decision = GetPlacementDecision(
            hwnd,
            foreground,
            foreground == IntPtr.Zero ? string.Empty : GetWindowClassName(foreground),
            GetValidLastApplicationForeground());

        var target = decision.Mode switch
        {
            DesktopLayerPlacementMode.PlaceBehindForegroundApplication => decision.InsertAfter,
            DesktopLayerPlacementMode.PlaceBehindPreviousApplication => decision.InsertAfter,
            _ => IntPtr.Zero
        };

        window.Topmost = false;
        SetWindowPosition(window, HwndNoTopmost);
        if (target == IntPtr.Zero)
        {
            return true;
        }

        if (decision.Mode == DesktopLayerPlacementMode.PlaceBehindForegroundApplication)
        {
            _lastApplicationForegroundHwnd = target;
        }

        return SetWindowPosition(window, target);
    }

    public bool IsWindowTopmost(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        return (GetWindowLongPtr(hwnd, GwlExStyle) & WsExTopmost) == WsExTopmost;
    }

    public bool IsWindowAbove(IntPtr hwnd, IntPtr otherHwnd)
    {
        if (hwnd == IntPtr.Zero || otherHwnd == IntPtr.Zero || hwnd == otherHwnd)
        {
            return false;
        }

        var current = GetWindow(otherHwnd, GwHwndPrev);
        while (current != IntPtr.Zero)
        {
            if (current == hwnd)
            {
                return true;
            }

            current = GetWindow(current, GwHwndPrev);
        }

        return false;
    }

    public static nint ToDesktopLayerStyle(nint style)
    {
        return (style & ~WsChild) | WsPopup | WsVisible;
    }

    public static nint ToDesktopLayerExtendedStyle(nint style)
    {
        return (style & ~WsExAppWindow & ~WsExTopmost) | WsExToolWindow | WsExNoActivate;
    }

    public static IntPtr ChooseDesktopHost(IEnumerable<DesktopHostCandidate> candidates)
    {
        var materialized = candidates.ToList();
        var drawableWorker = materialized.FirstOrDefault(candidate =>
            candidate.ClassName == "WorkerW" && candidate.IsDrawableWorker);
        if (drawableWorker.Hwnd != IntPtr.Zero)
        {
            return drawableWorker.Hwnd;
        }

        var shellView = materialized.FirstOrDefault(candidate =>
            candidate.ClassName == "SHELLDLL_DefView" && candidate.HasShellView);
        if (shellView.Hwnd != IntPtr.Zero)
        {
            return shellView.Hwnd;
        }

        var shellWorker = materialized.FirstOrDefault(candidate =>
            candidate.ClassName == "WorkerW" && candidate.HasShellView).Hwnd;
        if (shellWorker != IntPtr.Zero)
        {
            return shellWorker;
        }

        return materialized.FirstOrDefault(candidate =>
            candidate.ClassName == "Progman" && candidate.HasShellView).Hwnd;
    }

    public static DesktopChildPlacement GetChildWindowPlacement(int width, int height)
    {
        return new DesktopChildPlacement(0, 0, width, height);
    }

    private bool SetWindowPosition(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var source = PresentationSource.FromVisual(window);
        var transform = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var width = (int)Math.Round(window.Width * transform.M11);
        var height = (int)Math.Round(window.Height * transform.M22);
        var placement = GetChildWindowPlacement(width, height);

        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, SwRestore);
        }
        else
        {
            ShowWindow(hwnd, SwShowNoActivate);
        }

        var foreground = GetForegroundWindow();
        var rootForeground = foreground == IntPtr.Zero ? IntPtr.Zero : GetAncestor(foreground, GaRoot);
        var decision = GetPlacementDecision(
            hwnd,
            rootForeground,
            rootForeground == IntPtr.Zero ? string.Empty : GetWindowClassName(rootForeground),
            GetValidLastApplicationForeground());

        if (decision.Mode == DesktopLayerPlacementMode.PlaceBehindForegroundApplication)
        {
            _lastApplicationForegroundHwnd = decision.InsertAfter;
        }

        if (decision.Mode == DesktopLayerPlacementMode.KeepCurrentZOrder)
        {
            return SetWindowPos(
                hwnd,
                HwndTop,
                placement.X,
                placement.Y,
                placement.Width,
                placement.Height,
                SwpNoActivate | SwpShowWindow | SwpFrameChanged | SwpNoOwnerZOrder | SwpNoZOrder);
        }

        if (decision.Mode == DesktopLayerPlacementMode.BringToDesktopLayer)
        {
            window.Topmost = true;
        }
        else
        {
            window.Topmost = false;
            SetWindowPos(
                hwnd,
                HwndNoTopmost,
                placement.X,
                placement.Y,
                placement.Width,
                placement.Height,
                SwpNoActivate | SwpShowWindow | SwpFrameChanged | SwpNoOwnerZOrder);
        }

        var insertAfter = decision.Mode == DesktopLayerPlacementMode.BringToDesktopLayer
            ? HwndTopmost
            : decision.InsertAfter;
        if (SetWindowPos(
            hwnd,
            insertAfter,
            placement.X,
            placement.Y,
            placement.Width,
            placement.Height,
            SwpNoActivate | SwpShowWindow | SwpFrameChanged | SwpNoOwnerZOrder))
        {
            return true;
        }

        if (insertAfter == HwndTop)
        {
            return false;
        }

        return SetWindowPos(
            hwnd,
            HwndTop,
            placement.X,
            placement.Y,
            placement.Width,
            placement.Height,
            SwpNoActivate | SwpShowWindow | SwpFrameChanged | SwpNoOwnerZOrder | SwpNoZOrder);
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
        var width = (int)Math.Round(window.Width * transform.M11);
        var height = (int)Math.Round(window.Height * transform.M22);
        var placement = GetChildWindowPlacement(width, height);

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
            placement.X,
            placement.Y,
            placement.Width,
            placement.Height,
            SwpNoActivate | SwpShowWindow | SwpFrameChanged | SwpNoOwnerZOrder);
    }

    public static DesktopLayerPlacementDecision GetPlacementDecision(
        IntPtr ownHwnd,
        IntPtr foregroundRootHwnd,
        string foregroundRootClassName,
        IntPtr previousApplicationForegroundHwnd)
    {
        if (foregroundRootHwnd == IntPtr.Zero)
        {
            return new DesktopLayerPlacementDecision(
                DesktopLayerPlacementMode.KeepCurrentZOrder,
                IntPtr.Zero);
        }

        if (foregroundRootHwnd == ownHwnd || IsShellTransitionWindowClass(foregroundRootClassName))
        {
            return previousApplicationForegroundHwnd == IntPtr.Zero
                ? new DesktopLayerPlacementDecision(DesktopLayerPlacementMode.KeepCurrentZOrder, IntPtr.Zero)
                : new DesktopLayerPlacementDecision(
                    DesktopLayerPlacementMode.PlaceBehindPreviousApplication,
                    previousApplicationForegroundHwnd);
        }

        if (IsDesktopWindowClass(foregroundRootClassName))
        {
            return new DesktopLayerPlacementDecision(
                DesktopLayerPlacementMode.BringToDesktopLayer,
                HwndTopmost);
        }

        return new DesktopLayerPlacementDecision(
            DesktopLayerPlacementMode.PlaceBehindForegroundApplication,
            foregroundRootHwnd);
    }

    public static bool IsDesktopForeground(IntPtr foregroundHwnd, bool isShellForeground)
    {
        return foregroundHwnd == IntPtr.Zero || isShellForeground;
    }

    public static bool IsShellForeground(IntPtr hwnd)
    {
        return IsDesktopWindow(hwnd);
    }

    public static bool ShouldDemoteForForegroundTransition(
        IntPtr ownHwnd,
        IntPtr previousForegroundHwnd,
        IntPtr currentForegroundHwnd,
        bool isShellForeground,
        bool isWindowTopmost = false,
        bool isWindowAboveForeground = false)
    {
        if (IsDesktopForeground(currentForegroundHwnd, isShellForeground))
        {
            return false;
        }

        return currentForegroundHwnd == ownHwnd ||
            isWindowTopmost ||
            isWindowAboveForeground ||
            currentForegroundHwnd != previousForegroundHwnd;
    }

    private static bool IsDesktopWindow(IntPtr hwnd)
    {
        return IsDesktopWindowClass(GetWindowClassName(hwnd));
    }

    private IntPtr GetValidLastApplicationForeground()
    {
        if (_lastApplicationForegroundHwnd == IntPtr.Zero ||
            !IsWindow(_lastApplicationForegroundHwnd))
        {
            _lastApplicationForegroundHwnd = IntPtr.Zero;
        }

        return _lastApplicationForegroundHwnd;
    }

    private static bool IsDesktopWindowClass(string className)
    {
        return className is "Progman" or "WorkerW" or "SHELLDLL_DefView";
    }

    private static bool IsShellTransitionWindowClass(string className)
    {
        return className is
            "Shell_TrayWnd" or
            "Shell_SecondaryTrayWnd" or
            "NotifyIconOverflowWindow" or
            "DV2ControlHost" or
            "TaskListThumbnailWnd" or
            "MultitaskingViewFrame";
    }

    private void InstallMouseActivateHook(IntPtr hwnd)
    {
        if (_mouseActivateHookInstalled)
        {
            return;
        }

        var source = HwndSource.FromHwnd(hwnd);
        if (source is null)
        {
            return;
        }

        source.AddHook(NoActivateWindowProc);
        _mouseActivateHookInstalled = true;
    }

    private static IntPtr NoActivateWindowProc(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (message != WmMouseActivate)
        {
            return IntPtr.Zero;
        }

        handled = true;
        return new IntPtr(MaNoActivate);
    }

    private static IntPtr FindDesktopHost()
    {
        RefreshWorkerWindows();
        return ChooseDesktopHost(FindDesktopHostCandidates());
    }

    private static IEnumerable<DesktopHostCandidate> FindDesktopHostCandidates()
    {
        var progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
        {
            yield return CreateDesktopHostCandidate(progman, "Progman");
            var shellView = FindShellView(progman);
            if (shellView != IntPtr.Zero)
            {
                yield return new DesktopHostCandidate(shellView, "SHELLDLL_DefView", true, false);
            }
        }

        var workerWindows = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            if (GetWindowClassName(hwnd) == "WorkerW")
            {
                workerWindows.Add(hwnd);
            }

            return true;
        }, IntPtr.Zero);

        foreach (var workerWindow in workerWindows)
        {
            yield return CreateDesktopHostCandidate(workerWindow, "WorkerW");
            var shellView = FindShellView(workerWindow);
            if (shellView != IntPtr.Zero)
            {
                yield return new DesktopHostCandidate(shellView, "SHELLDLL_DefView", true, false);
            }
        }
    }

    private static DesktopHostCandidate CreateDesktopHostCandidate(IntPtr hwnd, string className)
    {
        var hasShellView = HasShellView(hwnd);
        var isDrawableWorker = className == "WorkerW" && IsWindowVisible(hwnd) && !hasShellView;
        return new DesktopHostCandidate(hwnd, className, hasShellView, isDrawableWorker);
    }

    private static bool IsUsableDesktopHost(IntPtr hwnd)
    {
        var className = GetWindowClassName(hwnd);
        return className == "WorkerW" || className == "Progman" || className == "SHELLDLL_DefView";
    }

    private static void RefreshWorkerWindows()
    {
        var progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
        {
            return;
        }

        SendMessageTimeout(
            progman,
            WmSpawnWorkerW,
            IntPtr.Zero,
            IntPtr.Zero,
            SmtoNormal,
            1000,
            out _);
    }

    private static bool HasShellView(IntPtr hwnd)
    {
        return FindShellView(hwnd) != IntPtr.Zero;
    }

    private static IntPtr FindShellView(IntPtr hwnd)
    {
        return FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var builder = new StringBuilder(256);
        return GetClassName(hwnd, builder, builder.Capacity) > 0 ? builder.ToString() : string.Empty;
    }

    private static string DescribeWindow(IntPtr hwnd)
    {
        return $"{FormatHwnd(hwnd)} class={GetWindowClassName(hwnd)}";
    }

    private static string DescribeRect(IntPtr hwnd)
    {
        return GetWindowRect(hwnd, out var rect)
            ? $"{rect.Left},{rect.Top},{rect.Right},{rect.Bottom}"
            : "unknown";
    }

    private static string FormatHwnd(IntPtr hwnd)
    {
        return $"0x{hwnd.ToInt64():x}";
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(IntPtr hWnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetParent(IntPtr hwnd);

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
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, int flags);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        int flags,
        int timeout,
        out IntPtr result);
}
