using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopBeautifier.Services;

public readonly record struct NativeDesktopPoint(int X, int Y);

public sealed record NativeDesktopItem(
    string ShellIdentity,
    string DisplayName,
    NativeDesktopPoint Position);

public sealed record NativeDesktopSnapshot(
    IReadOnlyList<NativeDesktopItem> Items,
    NativeDesktopPoint Spacing,
    NativeDesktopPoint ViewOriginScreen,
    bool AutoArrangeEnabled);

public interface INativeDesktopGateway
{
    string? LastError { get; }
    bool TryGetSnapshot(out NativeDesktopSnapshot snapshot);
    bool TryEnableManualPositioning();
    bool TryPositionItems(IReadOnlyDictionary<string, NativeDesktopPoint> positions);
    bool TrySetItemsVisible(IReadOnlyCollection<string> identities, bool visible);
}

/// <summary>
/// 通过 Windows Shell 的公开 COM 接口访问 Explorer 原生桌面视图。
/// 所有失败均转换为 false，调用方不得因 Explorer 暂时不可用而退出。
/// </summary>
public sealed class NativeDesktopGateway : INativeDesktopGateway
{
    private const int SwcDesktop = 0x8;
    private const int SwfoNeedDispatch = 0x1;
    private const uint SvgioAllView = 0x2;
    private const uint SvsiPositionItem = 0x80;
    private const uint ShgdnNormal = 0x0000;
    private const uint ShgdnForParsing = 0x8000;
    private static readonly Guid ClsidShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidShellBrowser = new("000214E2-0000-0000-C000-000000000046");
    private static readonly Guid IidFolderView = new("CDE725B0-CCC9-4519-917E-325D72FAB4CE");
    private static readonly Guid IidFolderView2 = new("1AF3A467-214F-4298-908E-06B03E0B39F9");
    private static readonly Guid IidShellFolder = new("000214E6-0000-0000-C000-000000000046");

    public string? LastError { get; private set; }

    public bool TryGetSnapshot(out NativeDesktopSnapshot snapshot)
    {
        snapshot = new NativeDesktopSnapshot([], new NativeDesktopPoint(0, 0), new NativeDesktopPoint(0, 0), false);
        DesktopViewSession? session = null;
        List<EnumeratedDesktopItem>? enumerated = null;
        try
        {
            session = OpenDesktopView();
            enumerated = EnumerateItems(session.FolderView, session.ShellFolder);
            ThrowIfFailed(session.FolderView.GetSpacing(out var spacing));
            var autoArrangeResult = session.FolderView.GetAutoArrange();
            var origin = GetDesktopViewOrigin();
            snapshot = new NativeDesktopSnapshot(
                enumerated.Select(item => item.Item).ToList(),
                new NativeDesktopPoint(spacing.X, spacing.Y),
                origin,
                autoArrangeResult == 0);
            LastError = null;
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
        finally
        {
            FreePidls(enumerated);
            session?.Dispose();
        }
    }

    public bool TryPositionItems(IReadOnlyDictionary<string, NativeDesktopPoint> positions)
    {
        if (positions.Count == 0)
        {
            LastError = null;
            return true;
        }

        DesktopViewSession? session = null;
        List<EnumeratedDesktopItem>? enumerated = null;
        try
        {
            session = OpenDesktopView();
            if (session.FolderView.GetAutoArrange() == 0)
            {
                if (!TryDisableAutoArrange(session.FolderView) || session.FolderView.GetAutoArrange() == 0)
                {
                    LastError = "Explorer 已启用自动排列图标，无法切换到手动排列。";
                    return false;
                }
            }

            enumerated = EnumerateItems(session.FolderView, session.ShellFolder);
            var byIdentity = enumerated.ToDictionary(
                item => NativeDesktopIdentity.Normalize(item.Item.ShellIdentity),
                item => item,
                StringComparer.OrdinalIgnoreCase);
            var pidls = new List<IntPtr>();
            var points = new List<NativePoint>();
            foreach (var pair in positions)
            {
                if (!byIdentity.TryGetValue(NativeDesktopIdentity.Normalize(pair.Key), out var item))
                {
                    continue;
                }

                pidls.Add(item.Pidl);
                points.Add(new NativePoint(pair.Value.X, pair.Value.Y));
            }

            if (pidls.Count == 0)
            {
                LastError = "没有找到需要移动的原生桌面图标。";
                return false;
            }

            var result = session.FolderView.SelectAndPositionItems(
                (uint)pidls.Count,
                pidls.ToArray(),
                points.ToArray(),
                SvsiPositionItem);
            ThrowIfFailed(result);
            LastError = null;
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
        finally
        {
            FreePidls(enumerated);
            session?.Dispose();
        }
    }

    public bool TryEnableManualPositioning()
    {
        DesktopViewSession? session = null;
        try
        {
            session = OpenDesktopView();
            if (session.FolderView.GetAutoArrange() != 0)
            {
                LastError = null;
                return true;
            }

            if (!TryDisableAutoArrange(session.FolderView) || session.FolderView.GetAutoArrange() == 0)
            {
                LastError = "Explorer 已启用自动排列图标，无法切换到手动排列。";
                return false;
            }

            LastError = null;
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
        finally
        {
            session?.Dispose();
        }
    }

    public bool TrySetItemsVisible(IReadOnlyCollection<string> identities, bool visible)
    {
        LastError = "原生桌面网关不再删除 Explorer 列表项；逐项显隐必须通过 DesktopFenceTap。";
        return false;
    }

    private static DesktopViewSession OpenDesktopView()
    {
        var shellWindowsType = Type.GetTypeFromCLSID(ClsidShellWindows, throwOnError: true)!;
        var shellWindows = Activator.CreateInstance(shellWindowsType)
            ?? throw new InvalidOperationException("无法创建 ShellWindows。" );
        object? desktopDispatch = null;
        object? shellBrowserObject = null;
        object? shellViewObject = null;
        IntPtr shellViewPointer = IntPtr.Zero;
        IntPtr folderViewPointer = IntPtr.Zero;
        IntPtr shellFolderPointer = IntPtr.Zero;
        try
        {
            dynamic windows = shellWindows;
            object location = Type.Missing;
            object root = Type.Missing;
            int hwnd;
            desktopDispatch = windows.FindWindowSW(
                ref location,
                ref root,
                SwcDesktop,
                out hwnd,
                SwfoNeedDispatch);
            if (desktopDispatch is not IServiceProvider serviceProvider)
            {
                throw new InvalidOperationException("Explorer 桌面窗口未提供 IServiceProvider。" );
            }

            var service = SidTopLevelBrowser;
            var browserInterface = IidShellBrowser;
            ThrowIfFailed(serviceProvider.QueryService(ref service, ref browserInterface, out shellBrowserObject));
            if (shellBrowserObject is not IShellBrowser shellBrowser)
            {
                throw new InvalidOperationException("无法取得 Explorer 桌面的 IShellBrowser。" );
            }

            ThrowIfFailed(shellBrowser.QueryActiveShellView(out shellViewPointer));
            shellViewObject = Marshal.GetObjectForIUnknown(shellViewPointer);
            if (shellViewObject is not IShellView shellView)
            {
                throw new InvalidOperationException("无法取得 Explorer 桌面的 IShellView。" );
            }
            var folderViewInterface = IidFolderView;
            ThrowIfFailed(Marshal.QueryInterface(shellViewPointer, ref folderViewInterface, out folderViewPointer));
            var folderView = (IFolderView)Marshal.GetObjectForIUnknown(folderViewPointer);
            var shellFolderInterface = IidShellFolder;
            ThrowIfFailed(folderView.GetFolder(ref shellFolderInterface, out shellFolderPointer));
            var shellFolder = (IShellFolder)Marshal.GetObjectForIUnknown(shellFolderPointer);
            return new DesktopViewSession(
                shellWindows,
                desktopDispatch,
                shellBrowserObject,
                shellView,
                folderView,
                shellFolder);
        }
        catch
        {
            ReleaseComObject(shellViewObject);
            ReleaseComObject(shellBrowserObject);
            ReleaseComObject(desktopDispatch);
            ReleaseComObject(shellWindows);
            throw;
        }
        finally
        {
            if (shellFolderPointer != IntPtr.Zero) Marshal.Release(shellFolderPointer);
            if (folderViewPointer != IntPtr.Zero) Marshal.Release(folderViewPointer);
            if (shellViewPointer != IntPtr.Zero) Marshal.Release(shellViewPointer);
        }
    }

    private static List<EnumeratedDesktopItem> EnumerateItems(IFolderView folderView, IShellFolder shellFolder)
    {
        ThrowIfFailed(folderView.ItemCount(SvgioAllView, out var count));
        var result = new List<EnumeratedDesktopItem>(Math.Max(0, count));
        try
        {
            for (var index = 0; index < count; index++)
            {
                ThrowIfFailed(folderView.Item(index, out var pidl));
                try
                {
                    ThrowIfFailed(folderView.GetItemPosition(pidl, out var position));
                    var identity = GetDisplayName(shellFolder, pidl, ShgdnForParsing);
                    var displayName = GetDisplayName(shellFolder, pidl, ShgdnNormal);
                    if (string.IsNullOrWhiteSpace(identity))
                    {
                        Marshal.FreeCoTaskMem(pidl);
                        continue;
                    }

                    result.Add(new EnumeratedDesktopItem(
                        new NativeDesktopItem(
                            NativeDesktopIdentity.Normalize(identity),
                            displayName,
                            new NativeDesktopPoint(position.X, position.Y)),
                        pidl,
                        index));
                }
                catch
                {
                    Marshal.FreeCoTaskMem(pidl);
                    throw;
                }
            }

            return result;
        }
        catch
        {
            foreach (var item in result)
            {
                Marshal.FreeCoTaskMem(item.Pidl);
            }

            throw;
        }
    }

    private static string GetDisplayName(IShellFolder folder, IntPtr pidl, uint flags)
    {
        ThrowIfFailed(folder.GetDisplayNameOf(pidl, flags, out var value));
        var buffer = new StringBuilder(32768);
        ThrowIfFailed(StrRetToBuf(ref value, pidl, buffer, (uint)buffer.Capacity));
        return buffer.ToString();
    }

    private static void ThrowIfFailed(int result)
    {
        if (result < 0)
        {
            Marshal.ThrowExceptionForHR(result);
        }
    }

    private static bool TryDisableAutoArrange(IFolderView folderView)
    {
        IntPtr unknown = IntPtr.Zero;
        IntPtr folderView2Pointer = IntPtr.Zero;
        object? folderView2Object = null;
        try
        {
            unknown = Marshal.GetIUnknownForObject(folderView);
            var interfaceId = IidFolderView2;
            if (Marshal.QueryInterface(unknown, ref interfaceId, out folderView2Pointer) < 0)
            {
                return false;
            }

            folderView2Object = Marshal.GetObjectForIUnknown(folderView2Pointer);
            return folderView2Object is IFolderView2 folderView2 &&
                folderView2.SetCurrentFolderFlags(0x00000005, 0) >= 0;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            ReleaseComObject(folderView2Object);
            if (folderView2Pointer != IntPtr.Zero) Marshal.Release(folderView2Pointer);
            if (unknown != IntPtr.Zero) Marshal.Release(unknown);
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.ReleaseComObject(value);
        }
    }

    private static void FreePidls(IEnumerable<EnumeratedDesktopItem>? items)
    {
        if (items is null)
        {
            return;
        }

        foreach (var item in items)
        {
            if (item.Pidl != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(item.Pidl);
            }
        }
    }

    private static NativeDesktopPoint GetDesktopViewOrigin()
    {
        var listView = FindDesktopListView();
        return listView != IntPtr.Zero && GetWindowRect(listView, out var rect)
            ? new NativeDesktopPoint(rect.Left, rect.Top)
            : new NativeDesktopPoint(0, 0);
    }

    private static IntPtr FindDesktopListView()
    {
        var progman = FindWindow("Progman", null);
        var shellView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (shellView != IntPtr.Zero)
        {
            return FindWindowEx(shellView, IntPtr.Zero, "SysListView32", "FolderView");
        }

        var result = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            var candidate = FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (candidate == IntPtr.Zero)
            {
                return true;
            }

            result = FindWindowEx(candidate, IntPtr.Zero, "SysListView32", "FolderView");
            return result == IntPtr.Zero;
        }, IntPtr.Zero);
        return result;
    }

    private sealed class EnumeratedDesktopItem(NativeDesktopItem item, IntPtr pidl, int index)
    {
        public NativeDesktopItem Item { get; } = item;
        public IntPtr Pidl { get; } = pidl;
        public int Index { get; } = index;
    }

    private sealed class DesktopViewSession(
        object shellWindows,
        object desktopDispatch,
        object shellBrowser,
        IShellView shellView,
        IFolderView folderView,
        IShellFolder shellFolder) : IDisposable
    {
        public IFolderView FolderView { get; } = folderView;
        public IShellFolder ShellFolder { get; } = shellFolder;
        public IShellView ShellView { get; } = shellView;

        public void Dispose()
        {
            ReleaseComObject(ShellFolder);
            ReleaseComObject(FolderView);
            if (!ReferenceEquals(ShellView, FolderView))
            {
                ReleaseComObject(ShellView);
            }
            ReleaseComObject(shellBrowser);
            ReleaseComObject(desktopDispatch);
            ReleaseComObject(shellWindows);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint(int x, int y)
    {
        public readonly int X = x;
        public readonly int Y = y;
    }

    [StructLayout(LayoutKind.Explicit, Size = 528)]
    private struct NativeStrRet
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public IntPtr Data;
    }

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(
            ref Guid service,
            ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out object result);
    }

    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
        [PreserveSig] int ContextSensitiveHelp(bool enterMode);
        [PreserveSig] int InsertMenusSB(IntPtr sharedMenu, IntPtr menuWidths);
        [PreserveSig] int SetMenuSB(IntPtr sharedMenu, IntPtr holeMenu, IntPtr activeObject);
        [PreserveSig] int RemoveMenusSB(IntPtr sharedMenu);
        [PreserveSig] int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string statusText);
        [PreserveSig] int EnableModelessSB(bool enable);
        [PreserveSig] int TranslateAcceleratorSB(IntPtr message, ushort commandId);
        [PreserveSig] int BrowseObject(IntPtr pidl, uint flags);
        [PreserveSig] int GetViewStateStream(uint mode, out IntPtr stream);
        [PreserveSig] int GetControlWindow(uint controlId, out IntPtr hwnd);
        [PreserveSig] int SendControlMsg(uint controlId, uint message, IntPtr wParam, IntPtr lParam, out IntPtr result);
        [PreserveSig] int QueryActiveShellView(out IntPtr shellView);
        [PreserveSig] int OnViewWindowActive(IntPtr shellView);
        [PreserveSig] int SetToolbarItems(IntPtr buttons, uint count, uint flags);
    }

    [ComImport]
    [Guid("000214E3-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellView
    {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
        [PreserveSig] int ContextSensitiveHelp(bool enterMode);
        [PreserveSig] int TranslateAccelerator(IntPtr message);
        [PreserveSig] int EnableModeless(bool enable);
        [PreserveSig] int UIActivate(uint state);
        [PreserveSig] int Refresh();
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
    private interface IFolderView2 : IFolderView
    {
        [PreserveSig] int SetGroupBy(IntPtr propertyKey, bool ascending);
        [PreserveSig] int GetGroupBy(IntPtr propertyKey, IntPtr ascending);
        [PreserveSig] int SetViewProperty(IntPtr pidl, IntPtr propertyKey, IntPtr propertyValue);
        [PreserveSig] int GetViewProperty(IntPtr pidl, IntPtr propertyKey, IntPtr propertyValue);
        [PreserveSig] int SetTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string propertyList);
        [PreserveSig] int SetExtendedTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string propertyList);
        [PreserveSig] int SetText(uint type, [MarshalAs(UnmanagedType.LPWStr)] string text);
        [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags);
    }

    [ComImport]
    [Guid("37A378C0-F82D-11CE-AE65-08002B2E1262")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolderView
    {
        [PreserveSig] int Rearrange(IntPtr sortParameter);
        [PreserveSig] int GetArrangeParam(out IntPtr sortParameter);
        [PreserveSig] int ArrangeGrid();
        [PreserveSig] int AutoArrange();
        [PreserveSig] int GetAutoArrange();
        [PreserveSig] int AddObject(IntPtr pidl, out uint itemIndex);
        [PreserveSig] int GetObject(out IntPtr pidl, uint itemIndex);
        [PreserveSig] int RemoveObject(IntPtr pidl, out uint itemIndex);
        [PreserveSig] int GetObjectCount(out uint count);
        [PreserveSig] int SetObjectCount(uint count, uint flags);
        [PreserveSig] int UpdateObject(IntPtr oldPidl, IntPtr newPidl, out uint itemIndex);
        [PreserveSig] int RefreshObject(IntPtr pidl, out uint itemIndex);
    }

    [ComImport]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr bindContext, string displayName, ref uint eaten, out IntPtr pidl, ref uint attributes);
        [PreserveSig] int EnumObjects(IntPtr hwnd, uint flags, out IntPtr enumIdList);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr bindContext, ref Guid interfaceId, out IntPtr result);
        [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr bindContext, ref Guid interfaceId, out IntPtr result);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid interfaceId, out IntPtr result);
        [PreserveSig] int GetAttributesOf(uint count, IntPtr pidls, ref uint attributes);
        [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint count, IntPtr pidls, ref Guid interfaceId, IntPtr reserved, out IntPtr result);
        [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint flags, out NativeStrRet name);
        [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, string name, uint flags, out IntPtr newPidl);
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrRetToBuf(
        ref NativeStrRet value,
        IntPtr pidl,
        StringBuilder buffer,
        uint bufferLength);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? windowName);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hwnd,
        uint message,
        IntPtr wParam,
        IntPtr lParam,
        uint flags,
        uint timeout,
        out IntPtr result);
}

public static class NativeDesktopIdentity
{
    public static string Normalize(string? identity)
    {
        if (string.IsNullOrWhiteSpace(identity))
        {
            return string.Empty;
        }

        var trimmed = identity.Trim();
        try
        {
            if (Path.IsPathFullyQualified(trimmed))
            {
                return Path.GetFullPath(trimmed).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // 非文件系统 parsing name 保留 Shell 原始身份。
        }

        return trimmed;
    }
}
