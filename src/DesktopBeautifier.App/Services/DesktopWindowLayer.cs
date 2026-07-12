using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Diagnostics;
using System.Windows.Media;

namespace DesktopBeautifier.Services;

public readonly record struct DesktopHostCandidate(
    IntPtr Hwnd,
    string ClassName,
    bool HasShellView,
    bool IsDrawableWorker);

public readonly record struct DesktopChildPlacement(int X, int Y, int Width, int Height);

public readonly record struct DesktopZOrderCandidate(
    IntPtr Hwnd,
    string ClassName,
    int ProcessId,
    bool IsVisible,
    int Width,
    int Height);

public sealed class DesktopWindowLayer
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private static readonly IntPtr HwndTop = new(0);
    private const int SwpNoActivate = 0x0010;
    private const int SwpNoMove = 0x0002;
    private const int SwpNoSize = 0x0001;
    private const int SwpNoZOrder = 0x0004;
    private const int SwpShowWindow = 0x0040;
    private const int SwpFrameChanged = 0x0020;
    private const int SwpNoOwnerZOrder = 0x0200;
    private const int SwRestore = 9;
    private const int SwShowNoActivate = 4;
    private const int WmSpawnWorkerW = 0x052C;
    private const int WmMouseActivate = 0x0021;
    private const int WmNcHitTest = 0x0084;
    private const int MaNoActivate = 3;
    private static readonly IntPtr HtTransparent = new(-1);
    private const int GaRoot = 2;
    private const int SmtoNormal = 0x0000;
    private static readonly nint WsChild = 0x40000000;
    private static readonly nint WsVisible = 0x10000000;
    private static readonly nint WsPopup = unchecked((nint)0x80000000);
    private static readonly nint WsExAppWindow = 0x00040000;
    private static readonly nint WsExTopmost = 0x00000008;
    private static readonly nint WsExToolWindow = 0x00000080;
    private static readonly nint WsExNoActivate = 0x08000000;
    private static readonly nint WsExTransparent = 0x00000020;

    public string LastStatus { get; private set; } = "Desktop layer has not attached yet.";
    private bool _mouseActivateHookInstalled;
    private bool _inputTransparent;
    private Func<int, int, bool>? _interactiveHitTest;

    public bool AttachToDesktop(Window window, DesktopWindowBounds bounds)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            LastStatus = "Desktop host attach skipped: main HWND is zero.";
            return false;
        }

        window.Topmost = false;
        InstallMouseActivateHook(hwnd);

        SetWindowLongPtr(hwnd, GwlStyle, ToDesktopLayerStyle(GetWindowLongPtr(hwnd, GwlStyle)));
        SetWindowLongPtr(hwnd, GwlExStyle, ToDesktopLayerExtendedStyle(GetWindowLongPtr(hwnd, GwlExStyle)));
        if ((GetWindowLongPtr(hwnd, GwlStyle) & WsChild) != 0)
        {
            SetParent(hwnd, IntPtr.Zero);
            SetWindowLongPtr(hwnd, GwlStyle, ToDesktopLayerStyle(GetWindowLongPtr(hwnd, GwlStyle)));
        }

        var positioned = SetWindowPosition(window, bounds, IntPtr.Zero);
        LastStatus = positioned
            ? $"Desktop layer attached: hwnd={FormatHwnd(hwnd)}, parent=top-level, rect={DescribeRect(hwnd)}, foreground={DescribeWindow(GetForegroundWindow())}."
            : $"Desktop layer attach failed: SetWindowPos failed, hwnd={FormatHwnd(hwnd)}.";
        return positioned;
    }

    public void SetInputTransparent(
        Window window,
        bool transparent,
        Func<int, int, bool>? interactiveHitTest = null)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        _inputTransparent = transparent;
        _interactiveHitTest = interactiveHitTest;
        var bounds = new DesktopWindowBounds(window.Left, window.Top, window.Width, window.Height);
        _ = AttachToDesktop(window, bounds);

        EnableWindow(hwnd, ShouldEnableNativeWindow(transparent));
        var updated = SetTransparentInputStyle(
            GetWindowLongPtr(hwnd, GwlExStyle),
            transparent);
        SetWindowLongPtr(hwnd, GwlExStyle, updated);
        SetWindowPos(
            hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder | SwpFrameChanged);
    }

    public static nint SetTransparentInputStyle(nint style, bool transparent)
    {
        return transparent ? style | WsExTransparent : style & ~WsExTransparent;
    }

    public void SetInteractiveRegionActive(Window window, bool active)
    {
        if (!_inputTransparent)
        {
            return;
        }

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var current = GetWindowLongPtr(hwnd, GwlExStyle);
        var updated = SetTransparentInputStyle(current, transparent: !active);
        if (updated == current)
        {
            return;
        }

        SetWindowLongPtr(hwnd, GwlExStyle, updated);
        SetWindowPos(
            hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder | SwpFrameChanged);
    }

    public static bool ShouldEnableNativeWindow(bool inputTransparent)
    {
        // 保持窗口启用，普通模式由 WM_NCHITTEST 的 HTTRANSPARENT 将内容区交还 Explorer。
        // 禁用顶层窗口会吞掉从分区内部开始的第二次图标拖拽。
        return true;
    }

    public static bool IsDesktopSurfacePoint(int x, int y)
    {
        var window = WindowFromPoint(new NativePoint(x, y));
        while (window != IntPtr.Zero)
        {
            var className = GetWindowClassName(window);
            if (className is "SysListView32" or "SHELLDLL_DefView" or "WorkerW" or "Progman")
            {
                return true;
            }

            if (GetProcessId(window) == Environment.ProcessId)
            {
                return true;
            }

            window = GetParent(window);
        }

        return false;
    }

    public bool ReattachIfNeeded(Window window, DesktopWindowBounds bounds)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            LastStatus = "Desktop layer health check skipped: main HWND is zero.";
            return false;
        }

        var parent = GetParent(hwnd);
        var style = GetWindowLongPtr(hwnd, GwlStyle);
        var extendedStyle = GetWindowLongPtr(hwnd, GwlExStyle);

        var source = PresentationSource.FromVisual(window);
        var transform = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var desiredPlacement = GetTopLevelWindowPlacement(
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            transform.M11,
            transform.M22);

        var hasCorrectPosition = false;
        if (GetWindowRect(hwnd, out var actualRect))
        {
            hasCorrectPosition =
                Math.Abs(actualRect.Left - desiredPlacement.X) < 2 &&
                Math.Abs(actualRect.Top - desiredPlacement.Y) < 2 &&
                Math.Abs((actualRect.Right - actualRect.Left) - desiredPlacement.Width) < 2 &&
                Math.Abs((actualRect.Bottom - actualRect.Top) - desiredPlacement.Height) < 2;
        }

        var zOrderCandidates = EnumerateZOrderCandidates().ToList();
        if (!NeedsTopLevelRepair(style, extendedStyle, parent != IntPtr.Zero) && hasCorrectPosition)
        {
            if (!NeedsDesktopLayerZOrderRepair(hwnd, zOrderCandidates))
            {
                LastStatus = $"Desktop layer health check ok: hwnd={FormatHwnd(hwnd)}, parent=top-level, rect={DescribeRect(hwnd)}.";
                return true;
            }

            return RestoreDesktopZOrder(window, zOrderCandidates);
        }

        if (parent != IntPtr.Zero)
        {
            SetParent(hwnd, IntPtr.Zero);
        }

        return AttachToDesktop(window, bounds);
    }

    public bool RestoreDesktopZOrder(Window window)
    {
        return RestoreDesktopZOrder(window, EnumerateZOrderCandidates());
    }

    public static nint ToDesktopLayerStyle(nint style)
    {
        return (style & ~WsChild) | WsPopup | WsVisible;
    }

    public static nint ToDesktopHostChildStyle(nint style)
    {
        return (style & ~WsPopup) | WsChild | WsVisible;
    }

    public static nint ToDesktopLayerExtendedStyle(nint style)
    {
        return (style & ~WsExAppWindow & ~WsExTopmost) | WsExToolWindow | WsExNoActivate;
    }

    public static bool NeedsTopLevelRepair(nint style, nint extendedStyle, bool hasParent)
    {
        return hasParent ||
            (style & WsChild) != 0 ||
            (style & WsPopup) == 0 ||
            (style & WsVisible) == 0 ||
            (extendedStyle & WsExAppWindow) != 0 ||
            (extendedStyle & WsExTopmost) != 0 ||
            (extendedStyle & WsExToolWindow) == 0 ||
            (extendedStyle & WsExNoActivate) == 0;
    }

    public static IntPtr ChooseDesktopHost(IEnumerable<DesktopHostCandidate> candidates)
    {
        var materialized = candidates.ToList();
        var drawableHost = materialized
            .Where(candidate =>
                candidate.Hwnd != IntPtr.Zero &&
                candidate.ClassName == "WorkerW" &&
                !candidate.HasShellView &&
                candidate.IsDrawableWorker)
            .Select(candidate => candidate.Hwnd)
            .FirstOrDefault();
        if (drawableHost != IntPtr.Zero)
        {
            return drawableHost;
        }

        return materialized
            .Where(candidate =>
                candidate.Hwnd != IntPtr.Zero &&
                candidate.ClassName is "WorkerW" or "Progman" &&
                candidate.HasShellView)
            .Select(candidate => candidate.Hwnd)
            .FirstOrDefault();
    }

    public static DesktopChildPlacement GetChildWindowPlacement(int width, int height)
    {
        return GetChildWindowPlacement(0, 0, width, height);
    }

    public static DesktopChildPlacement GetTopLevelWindowPlacement(double x, double y, double width, double height)
    {
        return GetTopLevelWindowPlacement(x, y, width, height, 1, 1);
    }

    public static DesktopChildPlacement GetTopLevelWindowPlacement(
        double x,
        double y,
        double width,
        double height,
        double scaleX,
        double scaleY)
    {
        return new DesktopChildPlacement(
            (int)Math.Round(x * scaleX),
            (int)Math.Round(y * scaleY),
            (int)Math.Round(width * scaleX),
            (int)Math.Round(height * scaleY));
    }

    public static DesktopChildPlacement GetChildWindowPlacement(int x, int y, int width, int height)
    {
        return new DesktopChildPlacement(x, y, width, height);
    }

    public static DesktopChildPlacement GetChildWindowPlacement(
        int x,
        int y,
        int width,
        int height,
        int parentScreenX,
        int parentScreenY)
    {
        return new DesktopChildPlacement(x - parentScreenX, y - parentScreenY, width, height);
    }

    public static IntPtr ChooseDesktopLayerInsertAfter(
        IntPtr self,
        IEnumerable<DesktopZOrderCandidate> zOrderCandidates)
    {
        var materialized = zOrderCandidates.ToList();
        var bottommostApplicationWindow = materialized
            .Where(candidate => IsApplicationZOrderCandidate(self, candidate))
            .Select(candidate => candidate.Hwnd)
            .LastOrDefault();

        if (bottommostApplicationWindow != IntPtr.Zero)
        {
            return bottommostApplicationWindow;
        }

        return HwndTop;
    }

    public static bool NeedsDesktopLayerZOrderRepair(
        IntPtr self,
        IEnumerable<DesktopZOrderCandidate> zOrderCandidates)
    {
        var hasReachedDesktopLayer = false;
        foreach (var candidate in zOrderCandidates)
        {
            if (candidate.Hwnd == self)
            {
                hasReachedDesktopLayer = true;
                continue;
            }

            if (!hasReachedDesktopLayer &&
                candidate.IsVisible &&
                IsDesktopClassName(candidate.ClassName))
            {
                return true;
            }

            if (hasReachedDesktopLayer && IsApplicationZOrderCandidate(self, candidate))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryAttachToDesktopHost(Window window, IntPtr hwnd)
    {
        var host = FindDesktopHost();
        if (host == IntPtr.Zero)
        {
            return false;
        }

        SetWindowLongPtr(hwnd, GwlStyle, ToDesktopHostChildStyle(GetWindowLongPtr(hwnd, GwlStyle)));
        SetWindowLongPtr(hwnd, GwlExStyle, ToDesktopLayerExtendedStyle(GetWindowLongPtr(hwnd, GwlExStyle)));
        if (GetParent(hwnd) != host)
        {
            SetParent(hwnd, host);
            if (GetParent(hwnd) != host)
            {
                LastStatus = $"Desktop layer host attach failed: SetParent failed, hwnd={FormatHwnd(hwnd)}, host={DescribeWindow(host)}.";
                return false;
            }
        }

        var bounds = new DesktopWindowBounds(window.Left, window.Top, window.Width, window.Height);
        var positioned = SetWindowPosition(window, bounds, host);
        LastStatus = positioned
            ? $"Desktop layer attached: hwnd={FormatHwnd(hwnd)}, parent={DescribeWindow(host)}, rect={DescribeRect(hwnd)}, foreground={DescribeWindow(GetForegroundWindow())}."
            : $"Desktop layer host attach failed: SetWindowPos failed, hwnd={FormatHwnd(hwnd)}, host={DescribeWindow(host)}.";
        return positioned;
    }

    private bool SetWindowPosition(Window window, DesktopWindowBounds bounds, IntPtr parent)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var source = PresentationSource.FromVisual(window);
        var transform = source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var topLevelPlacement = GetTopLevelWindowPlacement(
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            transform.M11,
            transform.M22);
        var placement = parent != IntPtr.Zero && GetWindowRect(parent, out var parentRect)
            ? GetChildWindowPlacement(
                topLevelPlacement.X,
                topLevelPlacement.Y,
                topLevelPlacement.Width,
                topLevelPlacement.Height,
                parentRect.Left,
                parentRect.Top)
            : topLevelPlacement;

        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, SwRestore);
        }
        else
        {
            ShowWindow(hwnd, SwShowNoActivate);
        }

        var insertAfter = parent == IntPtr.Zero
            ? GetDesktopLayerInsertAfter(hwnd)
            : HwndTop;
        return SetWindowPos(
            hwnd,
            insertAfter,
            placement.X,
            placement.Y,
            placement.Width,
            placement.Height,
            SwpNoActivate | SwpShowWindow | SwpFrameChanged | SwpNoOwnerZOrder);
    }

    private static IntPtr GetDesktopLayerInsertAfter(IntPtr hwnd)
    {
        return ChooseDesktopLayerInsertAfter(hwnd, EnumerateZOrderCandidates());
    }

    private static bool IsDesktopWindow(IntPtr hwnd)
    {
        var className = GetWindowClassName(hwnd);
        return className is "Progman" or "WorkerW" or "SHELLDLL_DefView";
    }

    private static bool IsApplicationZOrderCandidate(IntPtr self, DesktopZOrderCandidate candidate)
    {
        if (!candidate.IsVisible ||
            candidate.Hwnd == IntPtr.Zero ||
            candidate.Hwnd == self ||
            candidate.Width <= 0 ||
            candidate.Height <= 0)
        {
            return false;
        }

        if (candidate.ProcessId == Environment.ProcessId)
        {
            return false;
        }

        return !IsDesktopClassName(candidate.ClassName) &&
            !TaskbarWindowFinder.IsTaskbarClassName(candidate.ClassName);
    }

    private static bool IsDesktopClassName(string className)
    {
        return className is "Progman" or "WorkerW" or "SHELLDLL_DefView";
    }

    private static IEnumerable<DesktopZOrderCandidate> EnumerateZOrderCandidates()
    {
        var candidates = new List<DesktopZOrderCandidate>();
        EnumWindows((hwnd, _) =>
        {
            var className = GetWindowClassName(hwnd);
            var width = 0;
            var height = 0;
            if (GetWindowRect(hwnd, out var rect))
            {
                width = Math.Max(0, rect.Right - rect.Left);
                height = Math.Max(0, rect.Bottom - rect.Top);
            }

            candidates.Add(new DesktopZOrderCandidate(
                hwnd,
                className,
                GetProcessId(hwnd),
                IsWindowVisible(hwnd),
                width,
                height));
            return true;
        }, IntPtr.Zero);

        return candidates;
    }

    private bool RestoreDesktopZOrder(
        Window window,
        IEnumerable<DesktopZOrderCandidate> zOrderCandidates)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            LastStatus = "Desktop layer Z-order restore skipped: main HWND is zero.";
            return false;
        }

        var insertAfter = ChooseDesktopLayerInsertAfter(hwnd, zOrderCandidates);
        var restored = SetWindowPos(
            hwnd,
            insertAfter,
            0,
            0,
            0,
            0,
            SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
        LastStatus = restored
            ? $"Desktop layer Z-order restored: hwnd={FormatHwnd(hwnd)}, insertAfter={DescribeWindow(insertAfter)}."
            : $"Desktop layer Z-order restore failed: hwnd={FormatHwnd(hwnd)}, insertAfter={DescribeWindow(insertAfter)}.";
        return restored;
    }

    private static int GetProcessId(IntPtr hwnd)
    {
        _ = GetWindowThreadProcessId(hwnd, out var processId);
        return unchecked((int)processId);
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

    private IntPtr NoActivateWindowProc(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (message == WmNcHitTest && _inputTransparent)
        {
            var packedPoint = lParam.ToInt64();
            var x = unchecked((short)(packedPoint & 0xFFFF));
            var y = unchecked((short)((packedPoint >> 16) & 0xFFFF));
            if (_interactiveHitTest?.Invoke(x, y) != true)
            {
                handled = true;
                return HtTransparent;
            }
        }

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

            var childWorker = IntPtr.Zero;
            while ((childWorker = FindWindowEx(progman, childWorker, "WorkerW", null)) != IntPtr.Zero)
            {
                yield return CreateDesktopHostCandidate(childWorker, "WorkerW");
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
        return className is "WorkerW" or "Progman" && IsWindowVisible(hwnd);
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

    private static string GetProcessName(IntPtr handle)
    {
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

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, int flags);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint(int x, int y)
    {
        public readonly int X = x;
        public readonly int Y = y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnableWindow(IntPtr hwnd, bool enable);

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
