using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DesktopBeautifier.Services;

public sealed class DesktopIconVisibilityService
{
    private const int SwHide = 0;
    private const int SwShow = 5;
    private const int HwndBroadcast = 0xFFFF;
    private const int WmSettingChange = 0x001A;
    private const int SmtoAbortIfHung = 0x0002;
    private const string ExplorerAdvancedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string HideIconsValue = "HideIcons";

    public bool TrySetVisible(bool visible)
    {
        var registryApplied = TrySetRegistryVisible(visible);
        var shellView = FindDesktopShellView();
        if (shellView == IntPtr.Zero)
        {
            return registryApplied;
        }

        ShowWindow(shellView, visible ? SwShow : SwHide);

        var listView = FindWindowEx(shellView, IntPtr.Zero, "SysListView32", "FolderView");
        if (listView != IntPtr.Zero)
        {
            ShowWindow(listView, visible ? SwShow : SwHide);
        }

        return registryApplied || IsWindowVisible(shellView) == visible;
    }

    private static bool TrySetRegistryVisible(bool visible)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(ExplorerAdvancedKey);
            if (key is null)
            {
                return false;
            }

            key.SetValue(HideIconsValue, visible ? 0 : 1, RegistryValueKind.DWord);
            SendMessageTimeout(
                new IntPtr(HwndBroadcast),
                WmSettingChange,
                IntPtr.Zero,
                ExplorerAdvancedKey,
                SmtoAbortIfHung,
                100,
                out _);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr FindDesktopShellView()
    {
        var progman = FindWindow("Progman", null);
        var shellView = FindShellViewUnder(progman);
        if (shellView != IntPtr.Zero)
        {
            return shellView;
        }

        var result = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            var candidate = FindShellViewUnder(hwnd);
            if (candidate == IntPtr.Zero)
            {
                return true;
            }

            result = candidate;
            return false;
        }, IntPtr.Zero);

        return result;
    }

    private static IntPtr FindShellViewUnder(IntPtr parent)
    {
        if (parent == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        return FindWindowEx(parent, IntPtr.Zero, "SHELLDLL_DefView", null);
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        int msg,
        IntPtr wParam,
        string lParam,
        int flags,
        int timeout,
        out IntPtr result);
}
