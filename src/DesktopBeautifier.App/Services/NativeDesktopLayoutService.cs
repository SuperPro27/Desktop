using System.IO;
using System.Runtime.InteropServices;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed record NativeDesktopItemPlacement(
    ShellItemIdentity Identity,
    double ScreenX,
    double ScreenY);

public sealed record NativeDesktopLayoutSnapshot(
    int IconPixels,
    int CellWidthPixels,
    int CellHeightPixels,
    uint ViewMode,
    bool AutoArrange,
    IReadOnlyList<NativeDesktopItemPlacement> Items,
    bool IsComplete,
    string Status);

public sealed record NativeDesktopWritePosition(
    ShellItemIdentity Identity,
    double ScreenX,
    double ScreenY);

public sealed record NativeDesktopApplyResult(
    bool Succeeded,
    int RequestedCount,
    int AppliedCount,
    string Status);

public interface INativeDesktopLayoutService
{
    bool TryGetAvailability(out string status);
    bool TryCaptureLayout(out NativeDesktopLayoutSnapshot? snapshot);
    NativeDesktopApplyResult TryApplyPositions(IReadOnlyList<NativeDesktopWritePosition> positions);
}

public sealed class NativeDesktopLayoutService : INativeDesktopLayoutService
{
    private const int SwcDesktop = 8;
    private const int SwfoNeedDispatch = 1;
    private const uint SvgioAllView = 0x00000002;
    private const uint SvsiPositionItem = 0x00000080;
    private const uint SigdnDesktopAbsoluteParsing = 0x80028000;
    private const int CsidlDesktop = 0;
    private static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidShellBrowser = typeof(IShellBrowser).GUID;

    public bool TryGetAvailability(out string status)
    {
        if (!TryOpenDesktopView(out var context, out status) || context is null)
        {
            return false;
        }

        context.Dispose();
        status = "available";
        return true;
    }

    public bool TryCaptureLayout(out NativeDesktopLayoutSnapshot? snapshot)
    {
        snapshot = null;
        if (!TryOpenDesktopView(out var context, out var status) || context is null)
        {
            return false;
        }

        using (context)
        {
            try
            {
                var iconPixels = 48;
                var viewMode = 0u;
                if (context.FolderView2 is not null)
                {
                    var iconResult = context.FolderView2.GetViewModeAndIconSize(out viewMode, out var capturedPixels);
                    if (iconResult >= 0 && capturedPixels is >= 16 and <= 256)
                    {
                        iconPixels = capturedPixels;
                    }
                }
                else
                {
                    context.FolderView.GetCurrentViewMode(out viewMode);
                }

                var spacingResult = context.FolderView.GetSpacing(out var spacing);
                var cellWidth = spacingResult >= 0 && spacing.X is >= 32 and <= 512 ? spacing.X : 94;
                var cellHeight = spacingResult >= 0 && spacing.Y is >= 32 and <= 512 ? spacing.Y : 112;
                var countResult = context.FolderView.ItemCount(SvgioAllView, out var itemCount);
                if (countResult < 0 || itemCount < 0)
                {
                    snapshot = new NativeDesktopLayoutSnapshot(
                        iconPixels,
                        cellWidth,
                        cellHeight,
                        viewMode,
                        AutoArrange: context.FolderView.GetAutoArrange() == 0,
                        Items: [],
                        IsComplete: false,
                        Status: $"item-count-failed:0x{countResult:X8}");
                    return false;
                }

                using var desktopPidl = GetDesktopPidl();
                if (desktopPidl is null)
                {
                    snapshot = new NativeDesktopLayoutSnapshot(
                        iconPixels,
                        cellWidth,
                        cellHeight,
                        viewMode,
                        AutoArrange: context.FolderView.GetAutoArrange() == 0,
                        Items: [],
                        IsComplete: false,
                        Status: "desktop-pidl-unavailable");
                    return false;
                }

                var items = new List<NativeDesktopItemPlacement>(itemCount);
                var failedItems = 0;
                for (var index = 0; index < itemCount; index++)
                {
                    if (!TryReadItem(context, desktopPidl.DangerousGetHandle(), index, out var item) ||
                        item is null)
                    {
                        failedItems++;
                        continue;
                    }

                    items.Add(item);
                }

                var complete = failedItems == 0;
                snapshot = new NativeDesktopLayoutSnapshot(
                    iconPixels,
                    cellWidth,
                    cellHeight,
                    viewMode,
                    AutoArrange: context.FolderView.GetAutoArrange() == 0,
                    Items: items,
                    IsComplete: complete,
                    Status: complete ? "captured" : $"captured-partial:{failedItems}");
                return items.Count > 0 || itemCount == 0;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or ExternalException)
            {
                snapshot = new NativeDesktopLayoutSnapshot(
                    48,
                    94,
                    112,
                    0,
                    AutoArrange: false,
                    Items: [],
                    IsComplete: false,
                    Status: $"capture-failed:{ex.GetType().Name}");
                return false;
            }
        }
    }

    public NativeDesktopApplyResult TryApplyPositions(IReadOnlyList<NativeDesktopWritePosition> positions)
    {
        if (positions.Count == 0)
        {
            return new NativeDesktopApplyResult(true, 0, 0, "nothing-to-apply");
        }

        if (!TryOpenDesktopView(out var context, out var status) || context is null)
        {
            return new NativeDesktopApplyResult(false, positions.Count, 0, status);
        }

        using (context)
        {
            try
            {
                if (context.FolderView.ItemCount(SvgioAllView, out var itemCount) < 0 || itemCount < 0)
                {
                    return new NativeDesktopApplyResult(false, positions.Count, 0, "item-count-failed");
                }

                using var desktopPidl = GetDesktopPidl();
                if (desktopPidl is null)
                {
                    return new NativeDesktopApplyResult(false, positions.Count, 0, "desktop-pidl-unavailable");
                }

                var requestedByIdentity = positions
                    .GroupBy(position => ShellItemIdentityComparer.EffectiveName(position.Identity), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
                var applied = 0;
                for (var index = 0; index < itemCount; index++)
                {
                    if (context.FolderView.Item(index, out var childPidlPointer) < 0 ||
                        childPidlPointer == IntPtr.Zero)
                    {
                        continue;
                    }

                    using var childPidl = new SafePidlHandle(childPidlPointer);
                    var identity = TryCreateIdentity(desktopPidl.DangerousGetHandle(), childPidlPointer);
                    if (identity is null ||
                        !requestedByIdentity.TryGetValue(
                            ShellItemIdentityComparer.EffectiveName(identity),
                            out var requested))
                    {
                        continue;
                    }

                    var point = new NativePoint(
                        checked((int)Math.Round(requested.ScreenX)),
                        checked((int)Math.Round(requested.ScreenY)));
                    if (!ScreenToClient(context.ListViewHandle, ref point))
                    {
                        continue;
                    }

                    var result = context.FolderView.SelectAndPositionItems(
                        1,
                        [childPidlPointer],
                        [point],
                        SvsiPositionItem);
                    if (result >= 0)
                    {
                        applied++;
                    }
                }

                var succeeded = applied == positions.Count;
                return new NativeDesktopApplyResult(
                    succeeded,
                    positions.Count,
                    applied,
                    succeeded ? "applied" : $"applied-partial:{applied}/{positions.Count}");
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or ExternalException or OverflowException)
            {
                return new NativeDesktopApplyResult(
                    false,
                    positions.Count,
                    0,
                    $"apply-failed:{ex.GetType().Name}");
            }
        }
    }

    private static bool TryReadItem(
        DesktopViewContext context,
        IntPtr desktopPidl,
        int index,
        out NativeDesktopItemPlacement? item)
    {
        item = null;
        if (context.FolderView.Item(index, out var childPidlPointer) < 0 ||
            childPidlPointer == IntPtr.Zero)
        {
            return false;
        }

        using var childPidl = new SafePidlHandle(childPidlPointer);
        if (context.FolderView.GetItemPosition(childPidlPointer, out var point) < 0)
        {
            return false;
        }

        var identity = TryCreateIdentity(desktopPidl, childPidlPointer);
        if (identity is null || !ClientToScreen(context.ListViewHandle, ref point))
        {
            return false;
        }

        item = new NativeDesktopItemPlacement(identity, point.X, point.Y);
        return true;
    }

    private static ShellItemIdentity? TryCreateIdentity(IntPtr desktopPidl, IntPtr childPidl)
    {
        var absolutePidlPointer = ILCombine(desktopPidl, childPidl);
        if (absolutePidlPointer == IntPtr.Zero)
        {
            return null;
        }

        using var absolutePidl = new SafePidlHandle(absolutePidlPointer);
        var namePointer = IntPtr.Zero;
        try
        {
            if (SHGetNameFromIDList(
                    absolutePidlPointer,
                    SigdnDesktopAbsoluteParsing,
                    out namePointer) != 0 ||
                namePointer == IntPtr.Zero)
            {
                return null;
            }

            var parsingName = Marshal.PtrToStringUni(namePointer);
            if (string.IsNullOrWhiteSpace(parsingName))
            {
                return null;
            }

            return new ShellItemIdentity
            {
                ParsingName = parsingName,
                FileSystemPath = Path.IsPathFullyQualified(parsingName) ? parsingName : null
            };
        }
        finally
        {
            if (namePointer != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(namePointer);
            }
        }
    }

    private static SafePidlHandle? GetDesktopPidl()
    {
        return SHGetSpecialFolderLocation(IntPtr.Zero, CsidlDesktop, out var pidl) == 0 &&
            pidl != IntPtr.Zero
            ? new SafePidlHandle(pidl)
            : null;
    }

    private static bool TryOpenDesktopView(
        out DesktopViewContext? context,
        out string status)
    {
        context = null;
        object? shellWindowsObject = null;
        object? dispatch = null;
        object? browserObject = null;
        object? shellView = null;
        try
        {
            var shellWindowsType = Type.GetTypeFromCLSID(
                new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"));
            if (shellWindowsType is null)
            {
                status = "shell-windows-unavailable";
                return false;
            }

            shellWindowsObject = Activator.CreateInstance(shellWindowsType);
            if (shellWindowsObject is not IShellWindows shellWindows)
            {
                status = "shell-windows-interface-unavailable";
                return false;
            }

            object location = 0;
            object root = 0;
            dispatch = shellWindows.FindWindowSW(
                ref location,
                ref root,
                SwcDesktop,
                out _,
                SwfoNeedDispatch);
            if (dispatch is not IComServiceProvider serviceProvider)
            {
                status = "desktop-service-provider-unavailable";
                return false;
            }

            var serviceGuid = SidTopLevelBrowser;
            var interfaceGuid = IidShellBrowser;
            var queryResult = serviceProvider.QueryService(
                ref serviceGuid,
                ref interfaceGuid,
                out var browserPointer);
            if (queryResult < 0 || browserPointer == IntPtr.Zero)
            {
                status = $"shell-browser-unavailable:0x{queryResult:X8}";
                return false;
            }

            try
            {
                browserObject = Marshal.GetObjectForIUnknown(browserPointer);
            }
            finally
            {
                Marshal.Release(browserPointer);
            }

            if (browserObject is not IShellBrowser browser ||
                browser.QueryActiveShellView(out shellView) < 0 ||
                shellView is not IFolderView folderView)
            {
                status = "folder-view-unavailable";
                return false;
            }

            var listView = FindDesktopListView();
            if (listView == IntPtr.Zero)
            {
                status = "desktop-list-view-unavailable";
                return false;
            }

            context = new DesktopViewContext(
                shellWindowsObject,
                dispatch,
                browserObject,
                shellView,
                folderView,
                shellView as IFolderView2,
                listView);
            shellWindowsObject = null;
            dispatch = null;
            browserObject = null;
            shellView = null;
            status = "available";
            return true;
        }
        catch (Exception ex) when (
            ex is COMException or
            InvalidCastException or
            ExternalException or
            UnauthorizedAccessException)
        {
            status = $"desktop-view-failed:{ex.GetType().Name}";
            return false;
        }
        finally
        {
            ReleaseComObject(shellView);
            ReleaseComObject(browserObject);
            ReleaseComObject(dispatch);
            ReleaseComObject(shellWindowsObject);
        }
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
        EnumWindows((window, _) =>
        {
            var candidate = FindListViewUnder(window);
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

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            try
            {
                Marshal.ReleaseComObject(value);
            }
            catch (InvalidComObjectException)
            {
            }
        }
    }

    private sealed class DesktopViewContext : IDisposable
    {
        private readonly object _shellWindows;
        private readonly object _dispatch;
        private readonly object _browser;
        private readonly object _shellView;

        public DesktopViewContext(
            object shellWindows,
            object dispatch,
            object browser,
            object shellView,
            IFolderView folderView,
            IFolderView2? folderView2,
            IntPtr listViewHandle)
        {
            _shellWindows = shellWindows;
            _dispatch = dispatch;
            _browser = browser;
            _shellView = shellView;
            FolderView = folderView;
            FolderView2 = folderView2;
            ListViewHandle = listViewHandle;
        }

        public IFolderView FolderView { get; }
        public IFolderView2? FolderView2 { get; }
        public IntPtr ListViewHandle { get; }

        public void Dispose()
        {
            ReleaseComObject(_shellView);
            ReleaseComObject(_browser);
            ReleaseComObject(_dispatch);
            ReleaseComObject(_shellWindows);
        }
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public NativePoint(int x, int y)
        {
            X = x;
            Y = y;
        }

        public int X;
        public int Y;
    }

    [ComImport]
    [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellWindows
    {
        [DispId(0x60020008)]
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object FindWindowSW(
            [In] ref object location,
            [In] ref object locationRoot,
            int shellWindowClass,
            out int windowHandle,
            int options);
    }

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IComServiceProvider
    {
        [PreserveSig]
        int QueryService(
            ref Guid service,
            ref Guid interfaceId,
            out IntPtr result);
    }

    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig] int GetWindow(out IntPtr window);
        [PreserveSig] int ContextSensitiveHelp(bool enterMode);
        [PreserveSig] int InsertMenusSB(IntPtr sharedMenu, IntPtr menuWidths);
        [PreserveSig] int SetMenuSB(IntPtr sharedMenu, IntPtr reserved, IntPtr activeObject);
        [PreserveSig] int RemoveMenusSB(IntPtr sharedMenu);
        [PreserveSig] int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string statusText);
        [PreserveSig] int EnableModelessSB(bool enable);
        [PreserveSig] int TranslateAcceleratorSB(IntPtr message, ushort commandId);
        [PreserveSig] int BrowseObject(IntPtr pidl, uint flags);
        [PreserveSig] int GetViewStateStream(uint mode, out IntPtr stream);
        [PreserveSig] int GetControlWindow(uint controlId, out IntPtr window);
        [PreserveSig] int SendControlMsg(uint controlId, uint message, IntPtr wParam, IntPtr lParam, out IntPtr result);
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out object shellView);
    }

    [ComImport]
    [Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderView
    {
        [PreserveSig] int GetCurrentViewMode(out uint viewMode);
        [PreserveSig] int SetCurrentViewMode(uint viewMode);
        [PreserveSig] int GetFolder(ref Guid interfaceId, out IntPtr folder);
        [PreserveSig] int Item(int index, out IntPtr pidl);
        [PreserveSig] int ItemCount(uint flags, out int count);
        [PreserveSig] int Items(uint flags, ref Guid interfaceId, out IntPtr items);
        [PreserveSig] int GetSelectionMarkedItem(out int index);
        [PreserveSig] int GetFocusedItem(out int index);
        [PreserveSig] int GetItemPosition(IntPtr pidl, out NativePoint point);
        [PreserveSig] int GetSpacing(out NativePoint point);
        [PreserveSig] int GetDefaultSpacing(out NativePoint point);
        [PreserveSig] int GetAutoArrange();
        [PreserveSig] int SelectItem(int index, uint flags);
        [PreserveSig]
        int SelectAndPositionItems(
            uint count,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] pidls,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] NativePoint[] points,
            uint flags);
    }

    [ComImport]
    [Guid("1AF3A467-214F-4298-908E-06B03E0B39F9")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderView2
    {
        [PreserveSig] int GetCurrentViewMode(out uint viewMode);
        [PreserveSig] int SetCurrentViewMode(uint viewMode);
        [PreserveSig] int GetFolder(ref Guid interfaceId, out IntPtr folder);
        [PreserveSig] int Item(int index, out IntPtr pidl);
        [PreserveSig] int ItemCount(uint flags, out int count);
        [PreserveSig] int Items(uint flags, ref Guid interfaceId, out IntPtr items);
        [PreserveSig] int GetSelectionMarkedItem(out int index);
        [PreserveSig] int GetFocusedItem(out int index);
        [PreserveSig] int GetItemPosition(IntPtr pidl, out NativePoint point);
        [PreserveSig] int GetSpacing(out NativePoint point);
        [PreserveSig] int GetDefaultSpacing(out NativePoint point);
        [PreserveSig] int GetAutoArrange();
        [PreserveSig] int SelectItem(int index, uint flags);
        [PreserveSig]
        int SelectAndPositionItems(
            uint count,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] pidls,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] NativePoint[] points,
            uint flags);
        [PreserveSig] int SetGroupBy(IntPtr key, bool ascending);
        [PreserveSig] int GetGroupBy(IntPtr key, out bool ascending);
        [PreserveSig] int SetViewProperty(IntPtr pidl, IntPtr key, IntPtr value);
        [PreserveSig] int GetViewProperty(IntPtr pidl, IntPtr key, IntPtr value);
        [PreserveSig] int SetTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string properties);
        [PreserveSig] int SetExtendedTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string properties);
        [PreserveSig] int SetText(uint type, [MarshalAs(UnmanagedType.LPWStr)] string text);
        [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags);
        [PreserveSig] int GetCurrentFolderFlags(out uint flags);
        [PreserveSig] int GetSortColumnCount(out int count);
        [PreserveSig] int SetSortColumns(IntPtr columns, int count);
        [PreserveSig] int GetSortColumns(IntPtr columns, int count);
        [PreserveSig] int GetItem(int index, ref Guid interfaceId, out IntPtr item);
        [PreserveSig] int GetVisibleItem(int start, bool previous, out int index);
        [PreserveSig] int GetSelectedItem(int start, out int index);
        [PreserveSig] int GetSelection(bool noneImpliesFolder, out IntPtr shellItemArray);
        [PreserveSig] int GetSelectionState(IntPtr pidl, out uint flags);
        [PreserveSig] int InvokeVerbOnSelection([MarshalAs(UnmanagedType.LPWStr)] string verb);
        [PreserveSig] int SetViewModeAndIconSize(uint viewMode, int imageSize);
        [PreserveSig] int GetViewModeAndIconSize(out uint viewMode, out int imageSize);
    }

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHGetSpecialFolderLocation(
        IntPtr owner,
        int folder,
        out IntPtr pidl);

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern IntPtr ILCombine(
        IntPtr first,
        IntPtr second);

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHGetNameFromIDList(
        IntPtr pidl,
        uint nameType,
        out IntPtr name);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ScreenToClient(IntPtr window, ref NativePoint point);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindowEx(
        IntPtr parent,
        IntPtr childAfter,
        string className,
        string? windowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
}
