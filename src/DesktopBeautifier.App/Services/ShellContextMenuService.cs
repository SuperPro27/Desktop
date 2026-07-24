using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using DesktopBeautifier.Models;
using WpfPoint = System.Windows.Point;

namespace DesktopBeautifier.Services;

public interface IShellContextMenuService
{
    bool TryShow(ShellItemIdentity identity, Window owner, WpfPoint screenPoint, out ShellContextMenuAction action);
}

public sealed class ShellContextMenuService : IShellContextMenuService
{
    private const uint CmfNormal = 0x00000000;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmReturnCmd = 0x0100;
    private const uint MfByPosition = 0x00000400;
    private const uint MfSeparator = 0x00000800;
    private const uint MfString = 0x00000000;
    private const int SwShownormal = 1;
    private const int WmNull = 0x0000;
    private const int WmDrawItem = 0x002B;
    private const int WmMeasureItem = 0x002C;
    private const int WmInitMenuPopup = 0x0117;
    private const int WmMenuChar = 0x0120;
    private const uint RenameCommandId = 0x7FFF;
    private int _isWarm;
    private readonly IShellItemResolver _resolver;

    public ShellContextMenuService(IShellItemResolver? resolver = null)
    {
        _resolver = resolver ?? new ShellItemResolver();
    }

    public static ShellContextMenuPopupPolicy PopupPolicy { get; } = new(
        RequiresForegroundOwner: true,
        AfterCloseMessage: WmNull);

    public static ShellContextMenuCustomCommands CustomCommands { get; } = new(
        RenameLabel: "重命名",
        RenameCommandId: RenameCommandId,
        RenameInsertPosition: 1,
        SeparatorInsertPosition: 2);

    public bool TryShow(string path, Window owner, WpfPoint screenPoint)
    {
        return TryShow(path, owner, screenPoint, out _);
    }

    public bool TryShow(
        ShellItemIdentity identity,
        Window owner,
        WpfPoint screenPoint,
        out ShellContextMenuAction action)
    {
        return TryShowCore(identity, owner, screenPoint, out action);
    }

    public bool IsWarm => Volatile.Read(ref _isWarm) == 1;

    public void MarkWarm()
    {
        Volatile.Write(ref _isWarm, 1);
    }

    public bool WarmUp(string path)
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
            if (shellFolder.GetUIObjectOf(IntPtr.Zero, 1, childPidls, ref contextMenuId, IntPtr.Zero, out contextMenu) != 0)
            {
                return false;
            }

            hmenu = CreatePopupMenu();
            if (hmenu == IntPtr.Zero)
            {
                return false;
            }

            const uint firstCommand = 1;
            const uint lastCommand = RenameCommandId - 1;
            return contextMenu.QueryContextMenu(hmenu, 0, firstCommand, lastCommand, CmfNormal) >= 0;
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

    public bool TryShow(string path, Window owner, WpfPoint screenPoint, out ShellContextMenuAction action)
    {
        return TryShowCore(ShellItemIdentity.FromFileSystemPath(path), owner, screenPoint, out action);
    }

    private bool TryShowCore(
        ShellItemIdentity identity,
        Window owner,
        WpfPoint screenPoint,
        out ShellContextMenuAction action)
    {
        action = ShellContextMenuAction.None;
        var hmenu = IntPtr.Zero;
        IShellFolder? shellFolder = null;
        IContextMenu? contextMenu = null;
        IContextMenu2? contextMenu2 = null;
        IContextMenu3? contextMenu3 = null;
        HwndSource? ownerSource = null;
        HwndSourceHook? messageHook = null;

        try
        {
            var hwnd = new WindowInteropHelper(owner).Handle;
            if (!_resolver.TryResolve(identity, out var resolved) || resolved is null)
            {
                return false;
            }

            using (resolved)
            {
                var shellFolderId = typeof(IShellFolder).GUID;
                if (SHBindToParent(
                        resolved.Pidl.DangerousGetHandle(),
                        ref shellFolderId,
                        out shellFolder,
                        out var childPidl) != 0)
                {
                    return false;
                }

                var contextMenuId = typeof(IContextMenu).GUID;
                var childPidls = new[] { childPidl };
                if (shellFolder.GetUIObjectOf(hwnd, 1, childPidls, ref contextMenuId, IntPtr.Zero, out contextMenu) != 0)
                {
                    return false;
                }
            }

            hmenu = CreatePopupMenu();
            if (hmenu == IntPtr.Zero)
            {
                return false;
            }

            const uint firstCommand = 1;
            const uint lastCommand = RenameCommandId - 1;
            if (contextMenu.QueryContextMenu(hmenu, 0, firstCommand, lastCommand, CmfNormal) < 0)
            {
                return false;
            }
            InsertMenu(hmenu, CustomCommands.RenameInsertPosition, MfByPosition | MfString, RenameCommandId, CustomCommands.RenameLabel);
            InsertMenu(hmenu, CustomCommands.SeparatorInsertPosition, MfByPosition | MfSeparator, 0, null);

            contextMenu3 = contextMenu as IContextMenu3;
            contextMenu2 = contextMenu as IContextMenu2;
            ownerSource = HwndSource.FromHwnd(hwnd);
            if (ownerSource is not null && (contextMenu2 is not null || contextMenu3 is not null))
            {
                messageHook = (IntPtr _, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                {
                    if (!IsContextMenuMessage(message))
                    {
                        return IntPtr.Zero;
                    }

                    if (contextMenu3 is not null &&
                        contextMenu3.HandleMenuMsg2((uint)message, wParam, lParam, out var result) == 0)
                    {
                        handled = true;
                        return result;
                    }

                    if (contextMenu2 is not null &&
                        contextMenu2.HandleMenuMsg((uint)message, wParam, lParam) == 0)
                    {
                        handled = true;
                    }

                    return IntPtr.Zero;
                };
                ownerSource.AddHook(messageHook);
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

            if (command == RenameCommandId)
            {
                action = ShellContextMenuAction.Rename;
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
            if (ownerSource is not null && messageHook is not null)
            {
                ownerSource.RemoveHook(messageHook);
            }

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

        }
    }

    private static bool IsContextMenuMessage(int message)
    {
        return message is WmDrawItem or WmMeasureItem or WmInitMenuPopup or WmMenuChar;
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

    [DllImport("user32.dll", EntryPoint = "InsertMenuW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool InsertMenu(
        IntPtr hMenu,
        uint uPosition,
        uint uFlags,
        uint uIDNewItem,
        string? lpNewItem);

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

    [ComImport]
    [Guid("000214F4-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr menu, uint index, uint firstCommand, uint lastCommand, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO command);
        [PreserveSig] int GetCommandString(UIntPtr command, uint flags, uint reserved, IntPtr commandString, int length);
        [PreserveSig] int HandleMenuMsg(uint message, IntPtr wParam, IntPtr lParam);
    }

    [ComImport]
    [Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr menu, uint index, uint firstCommand, uint lastCommand, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO command);
        [PreserveSig] int GetCommandString(UIntPtr command, uint flags, uint reserved, IntPtr commandString, int length);
        [PreserveSig] int HandleMenuMsg(uint message, IntPtr wParam, IntPtr lParam);
        [PreserveSig] int HandleMenuMsg2(uint message, IntPtr wParam, IntPtr lParam, out IntPtr result);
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

public enum ShellContextMenuAction
{
    None,
    Rename
}

public sealed record ShellContextMenuPopupPolicy(
    bool RequiresForegroundOwner,
    int AfterCloseMessage);

public sealed record ShellContextMenuCustomCommands(
    string RenameLabel,
    uint RenameCommandId,
    uint RenameInsertPosition,
    uint SeparatorInsertPosition);
