using System.Runtime.InteropServices;
using System.Text;

namespace DesktopBeautifier.Services;

public sealed class TaskbarWindowFinder
{
    private const string PrimaryTaskbarClassName = "Shell_TrayWnd";
    private const string SecondaryTaskbarClassName = "Shell_SecondaryTrayWnd";

    public IReadOnlyList<IntPtr> FindTaskbars()
    {
        var taskbars = new List<IntPtr>();
        var primary = FindWindow(PrimaryTaskbarClassName, null);
        if (primary != IntPtr.Zero)
        {
            taskbars.Add(primary);
        }

        EnumWindows((handle, _) =>
        {
            if (handle == primary)
            {
                return true;
            }

            if (IsTaskbarClassName(GetWindowClassName(handle)))
            {
                taskbars.Add(handle);
            }

            return true;
        }, IntPtr.Zero);

        return taskbars.Distinct().ToList();
    }

    public static bool IsTaskbarClassName(string? className)
    {
        return string.Equals(className, PrimaryTaskbarClassName, StringComparison.Ordinal)
            || string.Equals(className, SecondaryTaskbarClassName, StringComparison.Ordinal);
    }

    private static string GetWindowClassName(IntPtr handle)
    {
        var builder = new StringBuilder(256);
        return GetClassName(handle, builder, builder.Capacity) > 0
            ? builder.ToString()
            : string.Empty;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
}
