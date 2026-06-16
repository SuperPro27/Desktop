using System.Runtime.InteropServices;

namespace DesktopBeautifier.Services;

public sealed class DesktopIconVisibilityService
{
    private const int SwHide = 0;
    private const int SwShow = 5;

    public bool TrySetVisible(bool visible)
    {
        var listView = FindDesktopListView();
        if (listView == IntPtr.Zero)
        {
            return false;
        }

        return ShowWindow(listView, visible ? SwShow : SwHide);
    }

    private static IntPtr FindDesktopListView()
    {
        var progman = FindWindow("Progman", null);
        var listView = FindListViewUnder(progman);
        if (listView != IntPtr.Zero)
        {
            return listView;
        }

        var result = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            var candidate = FindListViewUnder(hwnd);
            if (candidate == IntPtr.Zero)
            {
                return true;
            }

            result = candidate;
            return false;
        }, IntPtr.Zero);

        return result;
    }

    private static IntPtr FindListViewUnder(IntPtr parent)
    {
        if (parent == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var shellView = FindWindowEx(parent, IntPtr.Zero, "SHELLDLL_DefView", null);
        return shellView == IntPtr.Zero
            ? IntPtr.Zero
            : FindWindowEx(shellView, IntPtr.Zero, "SysListView32", "FolderView");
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
}
