using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public interface IShellDragDropService
{
    ShellDragDropResult DoDragDrop(FenceItemConfig item);
}

public sealed record ShellDragDropResult(
    bool Started,
    bool Canceled,
    System.Windows.DragDropEffects Effect,
    string? ErrorMessage);

public sealed class ShellDragDropService : IShellDragDropService
{
    private const int MkLeftButton = 0x0001;
    private const int DragDropSDrop = 0x00040100;
    private const int DragDropSCancel = 0x00040101;
    private const int DragDropSUseDefaultCursors = 0x00040102;
    private readonly IShellItemResolver _resolver;

    public static IReadOnlyList<string> PrivateFormatNames { get; } =
    [
        FenceDragData.VirtualDesktopItemIdFormat,
        FenceDragData.SourcePathFormat
    ];

    public ShellDragDropService(IShellItemResolver? resolver = null)
    {
        _resolver = resolver ?? new ShellItemResolver();
    }

    public ShellDragDropResult DoDragDrop(FenceItemConfig item)
    {
        if (!_resolver.TryResolve(item.ShellIdentity, out var resolved) || resolved is null)
        {
            return new ShellDragDropResult(false, false, System.Windows.DragDropEffects.None, "无法解析该 Shell 项目。");
        }

        using (resolved)
        {
            var parentPidl = IntPtr.Zero;
            System.Runtime.InteropServices.ComTypes.IDataObject? dataObject = null;
            System.Windows.DataObject? innerDataObject = null;
            try
            {
                parentPidl = ILClone(resolved.Pidl.DangerousGetHandle());
                if (parentPidl == IntPtr.Zero || !ILRemoveLastID(parentPidl))
                {
                    return new ShellDragDropResult(false, false, System.Windows.DragDropEffects.None, "无法解析 Shell 父目录。");
                }

                var folderId = typeof(IShellFolder).GUID;
                if (SHBindToParent(
                        resolved.Pidl.DangerousGetHandle(),
                        ref folderId,
                        out var parentFolder,
                        out var childPidl) != 0)
                {
                    return new ShellDragDropResult(false, false, System.Windows.DragDropEffects.None, "无法访问 Shell 父目录。");
                }

                Marshal.ReleaseComObject(parentFolder);
                var dataObjectId = typeof(System.Runtime.InteropServices.ComTypes.IDataObject).GUID;
                var childPidls = new[] { childPidl };
                innerDataObject = FenceDragData.CreateVirtualDesktopItemData(item);
                var createResult = SHCreateDataObject(
                    parentPidl,
                    1,
                    childPidls,
                    (System.Runtime.InteropServices.ComTypes.IDataObject)innerDataObject,
                    ref dataObjectId,
                    out dataObject);
                if (createResult != 0 || dataObject is null)
                {
                    return new ShellDragDropResult(
                        false,
                        false,
                        System.Windows.DragDropEffects.None,
                        $"无法创建 Shell 拖放数据（0x{createResult:X8}）。");
                }

                var source = new ShellDropSource();
                var allowed = (uint)(System.Windows.DragDropEffects.Copy |
                    System.Windows.DragDropEffects.Move |
                    System.Windows.DragDropEffects.Link);
                var dragResult = NativeDoDragDrop(dataObject, source, allowed, out var effect);
                return dragResult switch
                {
                    DragDropSDrop => new ShellDragDropResult(
                        true,
                        false,
                        (System.Windows.DragDropEffects)effect,
                        null),
                    DragDropSCancel => new ShellDragDropResult(
                        true,
                        true,
                        System.Windows.DragDropEffects.None,
                        null),
                    _ => new ShellDragDropResult(
                        true,
                        false,
                        System.Windows.DragDropEffects.None,
                        $"Shell 拖放失败（0x{dragResult:X8}）。")
                };
            }
            catch (COMException ex)
            {
                return new ShellDragDropResult(
                    false,
                    false,
                    System.Windows.DragDropEffects.None,
                    $"Shell 拖放失败（0x{ex.HResult:X8}）。");
            }
            finally
            {
                if (dataObject is not null)
                {
                    Marshal.ReleaseComObject(dataObject);
                }

                if (parentPidl != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(parentPidl);
                }
            }
        }
    }

    [ComImport]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class ShellDropSource : IDropSource
    {
        public int QueryContinueDrag(bool escapePressed, uint keyState)
        {
            if (escapePressed)
            {
                return DragDropSCancel;
            }

            return (keyState & MkLeftButton) == 0 ? DragDropSDrop : 0;
        }

        public int GiveFeedback(uint effect)
        {
            return DragDropSUseDefaultCursors;
        }
    }

    [ComImport]
    [Guid("00000121-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDropSource
    {
        [PreserveSig] int QueryContinueDrag([MarshalAs(UnmanagedType.Bool)] bool escapePressed, uint keyState);
        [PreserveSig] int GiveFeedback(uint effect);
    }

    [DllImport("shell32.dll")]
    private static extern IntPtr ILClone(IntPtr pidl);

    [DllImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ILRemoveLastID(IntPtr pidl);

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHBindToParent(
        IntPtr pidl,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellFolder parent,
        out IntPtr childPidl);

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHCreateDataObject(
        IntPtr parentPidl,
        uint childCount,
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] childPidls,
        [MarshalAs(UnmanagedType.Interface)] System.Runtime.InteropServices.ComTypes.IDataObject? innerDataObject,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out System.Runtime.InteropServices.ComTypes.IDataObject dataObject);

    [DllImport("ole32.dll", EntryPoint = "DoDragDrop", PreserveSig = true)]
    private static extern int NativeDoDragDrop(
        [MarshalAs(UnmanagedType.Interface)] System.Runtime.InteropServices.ComTypes.IDataObject dataObject,
        [MarshalAs(UnmanagedType.Interface)] IDropSource dropSource,
        uint allowedEffects,
        out uint effect);

}
