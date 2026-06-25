using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WpfPoint = System.Windows.Point;

namespace DesktopBeautifier.Services;

public sealed class ShellContextMenuService
{
    private const uint CmfNormal = 0x00000000;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;
    private const int SwShownormal = 1;
    private const int WmNull = 0x0000;

    public static ShellContextMenuPopupPolicy PopupPolicy { get; } = new(
        RequiresForegroundOwner: true,
        AfterCloseMessage: WmNull);

    public bool TryShow(string path, Window owner, WpfPoint screenPoint)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return false;
        }

        var pidl = IntPtr.Zero;
        var hmenu = IntPtr.Zero;
        IShellFolder? shellFolder = null;
        IContextMenu? contextMenu = null;

        try
        {
            var hwnd = new WindowInteropHelper(owner).Handle;
            var attributes = 0u;
            if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attributes) != 0 || pidl == IntPtr.Zero)
            {
                return false;
            }

            var shellFolderId = typeof(IShellFolder).GUID;
            if (SHBindToParent(pidl, ref shellFolderId, out shellFolder, out var childPidl) != 0)
            {
                return false;
            }

            var contextMenuId = typeof(IContextMenu).GUID;
            var childPidls = new[] { childPidl };
            if (shellFolder.GetUIObjectOf(hwnd, 1, childPidls, ref contextMenuId, IntPtr.Zero, out contextMenu) != 0)
            {
                return false;
            }

            hmenu = CreatePopupMenu();
            if (hmenu == IntPtr.Zero)
            {
                return false;
            }

            const uint firstCommand = 1;
            const uint lastCommand = 0x7FFF;
            if (contextMenu.QueryContextMenu(hmenu, 0, firstCommand, lastCommand, CmfNormal) < 0)
            {
                return false;
            }

            SetForegroundWindow(hwnd);
            var command = TrackPopupMenuEx(
                hmenu,
                TpmRightButton | TpmReturnCmd,
                (int)screenPoint.X,
                (int)screenPoint.Y,
                hwnd,
                IntPtr.Zero);
            PostMessage(hwnd, PopupPolicy.AfterCloseMessage, IntPtr.Zero, IntPtr.Zero);

            if (command == 0)
            {
                return true;
            }

            var info = new CMINVOKECOMMANDINFO
            {
                cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFO>(),
                hwnd = hwnd,
                lpVerb = new IntPtr(command - firstCommand),
                nShow = SwShownormal
            };

            return contextMenu.InvokeCommand(ref info) == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (hmenu != IntPtr.Zero)
            {
                DestroyMenu(hmenu);
            }

            if (contextMenu is not null)
            {
                Marshal.ReleaseComObject(contextMenu);
            }

            if (shellFolder is not null)
            {
                Marshal.ReleaseComObject(shellFolder);
            }

            if (pidl != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(pidl);
            }
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHParseDisplayName(
        string pszName,
        IntPtr pbc,
        out IntPtr ppidl,
        uint sfgaoIn,
        out uint psfgaoOut);

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHBindToParent(
        IntPtr pidl,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellFolder ppv,
        out IntPtr ppidlLast);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint TrackPopupMenuEx(
        IntPtr hmenu,
        uint fuFlags,
        int x,
        int y,
        IntPtr hwnd,
        IntPtr lptpm);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    [ComImport]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig]
        int ParseDisplayName(IntPtr hwnd, IntPtr pbc, string pszDisplayName, ref uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);

        [PreserveSig]
        int EnumObjects(IntPtr hwnd, int grfFlags, out IntPtr ppenumIdList);

        [PreserveSig]
        int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int CompareIDs(IntPtr lparam, IntPtr pidl1, IntPtr pidl2);

        [PreserveSig]
        int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int GetAttributesOf(uint cidl, IntPtr apidl, ref uint rgfInOut);

        [PreserveSig]
        int GetUIObjectOf(
            IntPtr hwndOwner,
            uint cidl,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] apidl,
            ref Guid riid,
            IntPtr rgfReserved,
            [MarshalAs(UnmanagedType.Interface)] out IContextMenu ppv);

        [PreserveSig]
        int GetDisplayNameOf(IntPtr pidl, uint uFlags, out IntPtr pName);

        [PreserveSig]
        int SetNameOf(IntPtr hwnd, IntPtr pidl, string pszName, uint uFlags, out IntPtr ppidlOut);
    }

    [ComImport]
    [Guid("000214E4-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);

        [PreserveSig]
        int InvokeCommand(ref CMINVOKECOMMANDINFO pici);

        [PreserveSig]
        int GetCommandString(UIntPtr idcmd, uint uflags, uint reserved, IntPtr commandString, int cch);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct CMINVOKECOMMANDINFO
    {
        public int cbSize;
        public int fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public int dwHotKey;
        public IntPtr hIcon;
    }
}

public sealed record ShellContextMenuPopupPolicy(
    bool RequiresForegroundOwner,
    int AfterCloseMessage);
