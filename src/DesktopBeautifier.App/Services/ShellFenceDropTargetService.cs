using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace DesktopBeautifier.Services;

public readonly record struct ShellFenceDropBounds(
    string FenceId,
    int X,
    int Y,
    int Width,
    int Height);

public sealed record ShellFenceDropResult(
    string FenceId,
    IReadOnlyList<string> ShellIdentities,
    int ScreenX,
    int ScreenY);

public interface IShellFenceDropTargetService : IDisposable
{
    string LastError { get; }

    bool Activate(
        IEnumerable<ShellFenceDropBounds> bounds,
        Func<ShellFenceDropResult, bool> onDrop);

    void Deactivate();
}

public sealed class ShellFenceDropTargetService : IShellFenceDropTargetService
{
    private readonly List<ShellFenceDropWindow> _windows = [];
    private bool _oleInitialized;

    public string LastError { get; private set; } = string.Empty;

    public bool Activate(
        IEnumerable<ShellFenceDropBounds> bounds,
        Func<ShellFenceDropResult, bool> onDrop)
    {
        Deactivate();
        LastError = string.Empty;
        if (!EnsureOleInitialized())
        {
            return false;
        }

        try
        {
            foreach (var item in bounds.Where(candidate => candidate.Width > 0 && candidate.Height > 0))
            {
                var window = new ShellFenceDropWindow(item, onDrop);
                if (!window.Register())
                {
                    LastError = window.LastError;
                    window.Dispose();
                    Deactivate();
                    return false;
                }

                _windows.Add(window);
            }

            return _windows.Count > 0;
        }
        catch (Exception ex)
        {
            LastError = $"Shell 分区拖放接收窗创建失败：{ex.Message}";
            Deactivate();
            return false;
        }
    }

    public void Deactivate()
    {
        foreach (var window in _windows)
        {
            window.Dispose();
        }

        _windows.Clear();
    }

    public void Dispose()
    {
        Deactivate();
        if (_oleInitialized)
        {
            OleUninitialize();
            _oleInitialized = false;
        }
    }

    public static int ChooseNonDestructiveEffect(int allowedEffects)
    {
        const int copy = 1;
        const int link = 4;
        return (allowedEffects & link) != 0
            ? link
            : (allowedEffects & copy) != 0
                ? copy
                : 0;
    }

    private bool EnsureOleInitialized()
    {
        if (_oleInitialized)
        {
            return true;
        }

        var result = OleInitialize(IntPtr.Zero);
        if (result < 0)
        {
            LastError = $"Shell 拖放 OLE 初始化失败：0x{result:X8}";
            return false;
        }

        _oleInitialized = true;
        return true;
    }

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(IntPtr reserved);

    [DllImport("ole32.dll")]
    private static extern void OleUninitialize();

    private sealed class ShellFenceDropWindow : IDisposable
    {
        private const int WsPopup = unchecked((int)0x80000000);
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;
        private const int SwShowNoActivate = 4;
        private const int SwpNoActivate = 0x0010;
        private const int SwpShowWindow = 0x0040;
        private static readonly IntPtr HwndTop = IntPtr.Zero;

        private readonly ShellFenceDropBounds _bounds;
        private readonly Func<ShellFenceDropResult, bool> _onDrop;
        private readonly OleDropTarget _dropTarget;
        private HwndSource? _source;
        private bool _registered;

        public ShellFenceDropWindow(
            ShellFenceDropBounds bounds,
            Func<ShellFenceDropResult, bool> onDrop)
        {
            _bounds = bounds;
            _onDrop = onDrop;
            _dropTarget = new OleDropTarget(bounds.FenceId, OnDrop);
        }

        public string LastError { get; private set; } = string.Empty;

        public bool Register()
        {
            var parameters = new HwndSourceParameters($"DesktopBeautifier.FenceDrop.{_bounds.FenceId}")
            {
                WindowStyle = WsPopup,
                ExtendedWindowStyle = WsExToolWindow | WsExNoActivate,
                PositionX = _bounds.X,
                PositionY = _bounds.Y,
                Width = _bounds.Width,
                Height = _bounds.Height,
                UsesPerPixelOpacity = true
            };
            _source = new HwndSource(parameters)
            {
                RootVisual = new Border
                {
                    Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0))
                }
            };

            // HwndSource 可能已为 WPF 注册默认 OLE 目标；该 HWND 只服务于本原型，先撤销再注册 Shell 目标。
            _ = RevokeDragDrop(_source.Handle);
            var result = RegisterDragDrop(_source.Handle, _dropTarget);
            if (result < 0)
            {
                LastError = $"分区 {_bounds.FenceId} 注册 IDropTarget 失败：0x{result:X8}";
                return false;
            }

            _registered = true;
            ShowWindow(_source.Handle, SwShowNoActivate);
            SetWindowPos(
                _source.Handle,
                HwndTop,
                _bounds.X,
                _bounds.Y,
                _bounds.Width,
                _bounds.Height,
                SwpNoActivate | SwpShowWindow);
            return true;
        }

        public void Dispose()
        {
            if (_source is null)
            {
                return;
            }

            if (_registered)
            {
                RevokeDragDrop(_source.Handle);
                _registered = false;
            }

            _source.Dispose();
            _source = null;
        }

        private bool OnDrop(IReadOnlyList<string> identities, OlePoint point)
        {
            return _onDrop(new ShellFenceDropResult(
                _bounds.FenceId,
                identities,
                point.X,
                point.Y));
        }

        [DllImport("ole32.dll")]
        private static extern int RegisterDragDrop(IntPtr hwnd, IOleDropTarget dropTarget);

        [DllImport("ole32.dll")]
        private static extern int RevokeDragDrop(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int command);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(
            IntPtr hwnd,
            IntPtr insertAfter,
            int x,
            int y,
            int width,
            int height,
            int flags);
    }

    [ComVisible(true)]
    private sealed class OleDropTarget : IOleDropTarget
    {
        private readonly string _fenceId;
        private readonly Func<IReadOnlyList<string>, OlePoint, bool> _onDrop;
        private int _effect;

        public OleDropTarget(
            string fenceId,
            Func<IReadOnlyList<string>, OlePoint, bool> onDrop)
        {
            _fenceId = fenceId;
            _onDrop = onDrop;
        }

        public int DragEnter(ComDataObject dataObject, int keyState, OlePoint point, ref int effect)
        {
            _effect = ShellDataObjectReader.CanRead(dataObject)
                ? ChooseNonDestructiveEffect(effect)
                : 0;
            effect = _effect;
            return 0;
        }

        public int DragOver(int keyState, OlePoint point, ref int effect)
        {
            effect = _effect & effect;
            return 0;
        }

        public int DragLeave()
        {
            _effect = 0;
            return 0;
        }

        public int Drop(ComDataObject dataObject, int keyState, OlePoint point, ref int effect)
        {
            var committed = false;
            try
            {
                var identities = ShellDataObjectReader.ReadIdentities(dataObject);
                if (identities.Count > 0)
                {
                    committed = _onDrop(identities, point);
                }
            }
            finally
            {
                // 只报告 LINK/COPY 这类非破坏性效果，绝不让 Explorer 删除或移动源文件。
                effect = committed ? _effect : 0;
                _effect = 0;
            }

            return 0;
        }
    }

    private static class ShellDataObjectReader
    {
        private static readonly Guid ShellItemArrayId = new("B63EA76D-1F85-456F-A19C-48159EFA858B");
        private const uint DesktopAbsoluteParsing = 0x80028000;

        public static bool CanRead(ComDataObject dataObject)
        {
            IShellItemArray? array = null;
            try
            {
                var interfaceId = ShellItemArrayId;
                return SHCreateShellItemArrayFromDataObject(
                    dataObject,
                    ref interfaceId,
                    out array) >= 0 &&
                    array is not null &&
                    array.GetCount(out var count) >= 0 &&
                    count > 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseComObject(array);
            }
        }

        public static IReadOnlyList<string> ReadIdentities(ComDataObject dataObject)
        {
            IShellItemArray? array = null;
            var identities = new List<string>();
            try
            {
                var interfaceId = ShellItemArrayId;
                var result = SHCreateShellItemArrayFromDataObject(
                    dataObject,
                    ref interfaceId,
                    out array);
                if (result < 0 || array is null || array.GetCount(out var count) < 0)
                {
                    return identities;
                }

                for (uint index = 0; index < count; index++)
                {
                    IShellItem? item = null;
                    try
                    {
                        if (array.GetItemAt(index, out item) < 0 ||
                            item.GetDisplayName(DesktopAbsoluteParsing, out var pointer) < 0 ||
                            pointer == IntPtr.Zero)
                        {
                            continue;
                        }

                        try
                        {
                            var identity = Marshal.PtrToStringUni(pointer);
                            if (!string.IsNullOrWhiteSpace(identity))
                            {
                                identities.Add(NativeDesktopIdentity.Normalize(identity));
                            }
                        }
                        finally
                        {
                            Marshal.FreeCoTaskMem(pointer);
                        }
                    }
                    finally
                    {
                        ReleaseComObject(item);
                    }
                }

                return identities.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
            finally
            {
                ReleaseComObject(array);
            }
        }

        private static void ReleaseComObject(object? value)
        {
            if (value is not null && Marshal.IsComObject(value))
            {
                Marshal.FinalReleaseComObject(value);
            }
        }

        [DllImport("shell32.dll", PreserveSig = true)]
        private static extern int SHCreateShellItemArrayFromDataObject(
            [MarshalAs(UnmanagedType.Interface)] ComDataObject dataObject,
            ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemArray shellItemArray);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct OlePoint
    {
        public readonly int X;
        public readonly int Y;
    }

    [Guid("00000122-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOleDropTarget
    {
        [PreserveSig]
        int DragEnter(
            [MarshalAs(UnmanagedType.Interface)] ComDataObject dataObject,
            int keyState,
            OlePoint point,
            ref int effect);

        [PreserveSig]
        int DragOver(int keyState, OlePoint point, ref int effect);

        [PreserveSig]
        int DragLeave();

        [PreserveSig]
        int Drop(
            [MarshalAs(UnmanagedType.Interface)] ComDataObject dataObject,
            int keyState,
            OlePoint point,
            ref int effect);
    }

    [ComImport]
    [Guid("B63EA76D-1F85-456F-A19C-48159EFA858B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        [PreserveSig]
        int BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId, out IntPtr result);

        [PreserveSig]
        int GetPropertyStore(int flags, ref Guid interfaceId, out IntPtr result);

        [PreserveSig]
        int GetPropertyDescriptionList(IntPtr propertyKey, ref Guid interfaceId, out IntPtr result);

        [PreserveSig]
        int GetAttributes(uint flags, uint mask, out uint attributes);

        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int GetItemAt(uint index, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [PreserveSig]
        int EnumItems(out IntPtr enumerator);
    }

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId, out IntPtr result);

        [PreserveSig]
        int GetParent([MarshalAs(UnmanagedType.Interface)] out IShellItem parent);

        [PreserveSig]
        int GetDisplayName(uint displayNameType, out IntPtr name);

        [PreserveSig]
        int GetAttributes(uint mask, out uint attributes);

        [PreserveSig]
        int Compare([MarshalAs(UnmanagedType.Interface)] IShellItem other, uint hint, out int order);
    }
}
