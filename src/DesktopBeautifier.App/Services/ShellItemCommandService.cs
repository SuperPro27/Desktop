using System.IO;
using System.Runtime.InteropServices;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public interface IShellItemCommandService
{
    bool InvokeDefault(ShellItemIdentity identity, IntPtr owner = default);
    ShellItemCommandResult Rename(ShellItemIdentity identity, string requestedName, IntPtr owner = default);
}

public sealed record ShellItemCommandResult(
    bool Succeeded,
    bool Canceled,
    ShellItemIdentity Identity,
    string DisplayName,
    string? ErrorMessage);

public sealed class ShellItemCommandService : IShellItemCommandService
{
    private const uint SeeMaskIdList = 0x00000004;
    private const uint SeeMaskNoAsync = 0x00000100;
    private const int SwShowNormal = 1;
    private readonly IShellItemResolver _resolver;

    public ShellItemCommandService(IShellItemResolver? resolver = null)
    {
        _resolver = resolver ?? new ShellItemResolver();
    }

    public bool InvokeDefault(ShellItemIdentity identity, IntPtr owner = default)
    {
        if (!_resolver.TryResolve(identity, out var resolved) || resolved is null)
        {
            return false;
        }

        using (resolved)
        {
            var info = new ShellExecuteInfo
            {
                Size = Marshal.SizeOf<ShellExecuteInfo>(),
                Mask = SeeMaskIdList | SeeMaskNoAsync,
                Owner = owner,
                IdList = resolved.Pidl.DangerousGetHandle(),
                Show = SwShowNormal
            };
            return ShellExecuteEx(ref info);
        }
    }

    public ShellItemCommandResult Rename(
        ShellItemIdentity identity,
        string requestedName,
        IntPtr owner = default)
    {
        var fallbackPath = identity.FileSystemPath ?? identity.ParsingName;
        var displayName = DesktopItemNames.FromPath(fallbackPath);
        var trimmedName = requestedName.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            return Failure(identity, displayName, "名称不能为空。");
        }

        if (trimmedName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return Failure(identity, displayName, "名称包含 Windows 不允许的字符。");
        }

        if (string.IsNullOrWhiteSpace(identity.FileSystemPath))
        {
            return Failure(identity, displayName, "当前项目暂不支持重命名。");
        }

        var targetPath = DesktopItemRenameService.BuildTargetPath(identity.FileSystemPath, trimmedName);
        if (string.Equals(identity.FileSystemPath, targetPath, StringComparison.OrdinalIgnoreCase))
        {
            return new ShellItemCommandResult(false, true, identity.Clone(), displayName, null);
        }

        if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            return Failure(identity, displayName, "同名项目已存在。");
        }

        if (!_resolver.TryResolve(identity, out var resolved) || resolved is null)
        {
            return Failure(identity, displayName, "无法解析该 Shell 项目。");
        }

        using (resolved)
        {
            IShellFolder? parentFolder = null;
            var renamedChild = IntPtr.Zero;
            try
            {
                var folderId = typeof(IShellFolder).GUID;
                if (SHBindToParent(
                        resolved.Pidl.DangerousGetHandle(),
                        ref folderId,
                        out parentFolder,
                        out var childPidl) != 0)
                {
                    return Failure(identity, displayName, "无法访问该项目的 Shell 父目录。");
                }

                var targetFileName = IsShellHiddenShortcutExtension(Path.GetExtension(identity.FileSystemPath))
                    ? Path.GetFileNameWithoutExtension(targetPath)
                    : Path.GetFileName(targetPath);
                var result = parentFolder.SetNameOf(owner, childPidl, targetFileName, 0, out renamedChild);
                if (result != 0)
                {
                    return Failure(identity, displayName, $"Windows Shell 重命名失败（0x{result:X8}）。");
                }

                var normalized = _resolver.Normalize(ShellItemIdentity.FromFileSystemPath(targetPath));
                return new ShellItemCommandResult(
                    true,
                    false,
                    normalized,
                    DesktopItemNames.FromPath(targetPath),
                    null);
            }
            catch (COMException ex)
            {
                return Failure(identity, displayName, $"Windows Shell 重命名失败（0x{ex.HResult:X8}）。");
            }
            finally
            {
                if (renamedChild != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(renamedChild);
                }

                if (parentFolder is not null)
                {
                    Marshal.ReleaseComObject(parentFolder);
                }
            }
        }
    }

    private static ShellItemCommandResult Failure(
        ShellItemIdentity identity,
        string displayName,
        string error)
    {
        return new ShellItemCommandResult(false, false, identity.Clone(), displayName, error);
    }

    private static bool IsShellHiddenShortcutExtension(string extension)
    {
        return string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".url", StringComparison.OrdinalIgnoreCase);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellExecuteInfo
    {
        public int Size;
        public uint Mask;
        public IntPtr Owner;
        public string? Verb;
        public string? File;
        public string? Parameters;
        public string? Directory;
        public int Show;
        public IntPtr Instance;
        public IntPtr IdList;
        public string? Class;
        public IntPtr ClassKey;
        public uint HotKey;
        public IntPtr IconOrMonitor;
        public IntPtr Process;
    }

    [ComImport]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, string displayName, ref uint eaten, out IntPtr pidl, ref uint attributes);
        [PreserveSig] int EnumObjects(IntPtr hwnd, int flags, out IntPtr enumIdList);
        [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr result);
        [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr result);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        [PreserveSig] int CreateViewObject(IntPtr owner, ref Guid riid, out IntPtr result);
        [PreserveSig] int GetAttributesOf(uint count, IntPtr pidls, ref uint attributes);
        [PreserveSig] int GetUIObjectOf(IntPtr owner, uint count, IntPtr[] pidls, ref Guid riid, IntPtr reserved, out IntPtr result);
        [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint flags, out IntPtr name);
        [PreserveSig] int SetNameOf(IntPtr owner, IntPtr pidl, string name, uint flags, out IntPtr renamedPidl);
    }

    [DllImport("shell32.dll", PreserveSig = true)]
    private static extern int SHBindToParent(
        IntPtr pidl,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellFolder parent,
        out IntPtr childPidl);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteEx(ref ShellExecuteInfo info);
}
