using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopBeautifier.Services;

public sealed class ShellIconService
{
    private static readonly object SystemImageListSync = new();
    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;
    private const uint ShgfiSysIconIndex = 0x000004000;
    private const uint ShgfiUseFileAttributes = 0x000000010;
    private const uint ShgfiPidl = 0x000000008;
    private const uint FileAttributeNormal = 0x00000080;
    private const uint FileAttributeDirectory = 0x00000010;
    private const int ShilLarge = 0x0;
    private const int ShilExtraLarge = 0x2;
    private const int ShilJumbo = 0x4;
    private const int IldTransparent = 0x00000001;

    public Icon? TryExtractIcon(string path)
    {
        return TryExtractIcon(path, 64);
    }

    public Icon? TryExtractIcon(string path, int desiredPixels)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (!File.Exists(path) && !Directory.Exists(path))
        {
            var parsingIcon = TryExtractFromParsingIdentity(path);
            if (parsingIcon is not null) return parsingIcon;
        }

        var iconSourcePath = ResolveIconSourcePath(path);
        var directIcon = TryExtractFromIconFile(iconSourcePath, desiredPixels);
        if (directIcon is not null)
        {
            return directIcon;
        }

        var imageListIcon = TryExtractFromSystemImageList(iconSourcePath, desiredPixels);
        if (imageListIcon is not null)
        {
            return imageListIcon;
        }

        var attributes = Directory.Exists(iconSourcePath) ? FileAttributeDirectory : FileAttributeNormal;
        var flags = ShgfiIcon | ShgfiLargeIcon;
        if (!File.Exists(iconSourcePath) && !Directory.Exists(iconSourcePath))
        {
            flags |= ShgfiUseFileAttributes;
        }

        var info = new ShFileInfo();
        var result = SHGetFileInfo(iconSourcePath, attributes, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), flags);
        if (result == IntPtr.Zero || info.IconHandle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            using var icon = Icon.FromHandle(info.IconHandle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(info.IconHandle);
        }
    }

    private static Icon? TryExtractFromParsingIdentity(string parsingIdentity)
    {
        var pidl = IntPtr.Zero;
        try
        {
            var attributes = 0u;
            if (SHParseDisplayName(parsingIdentity, IntPtr.Zero, out pidl, 0, out attributes) != 0 ||
                pidl == IntPtr.Zero)
            {
                return null;
            }

            var info = new ShFileInfo();
            var result = SHGetFileInfo(
                pidl,
                0,
                ref info,
                (uint)Marshal.SizeOf<ShFileInfo>(),
                ShgfiPidl | ShgfiIcon | ShgfiLargeIcon);
            if (result == IntPtr.Zero || info.IconHandle == IntPtr.Zero) return null;
            try
            {
                using var icon = Icon.FromHandle(info.IconHandle);
                return (Icon)icon.Clone();
            }
            finally
            {
                DestroyIcon(info.IconHandle);
            }
        }
        catch
        {
            return null;
        }
        finally
        {
            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
        }
    }

    private static Icon? TryExtractFromIconFile(string path, int desiredPixels)
    {
        if (!string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path))
        {
            return null;
        }

        try
        {
            using var icon = new Icon(path, desiredPixels, desiredPixels);
            return (Icon)icon.Clone();
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (ExternalException)
        {
            return null;
        }
    }

    private static Icon? TryExtractFromSystemImageList(string path, int desiredPixels)
    {
        lock (SystemImageListSync)
        {
            return TryExtractFromSystemImageListCore(path, desiredPixels);
        }
    }

    private static Icon? TryExtractFromSystemImageListCore(string path, int desiredPixels)
    {
        var attributes = Directory.Exists(path) ? FileAttributeDirectory : FileAttributeNormal;
        var flags = ShgfiSysIconIndex;
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            flags |= ShgfiUseFileAttributes;
        }

        var info = new ShFileInfo();
        var result = SHGetFileInfo(path, attributes, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), flags);
        if (result == IntPtr.Zero)
        {
            return null;
        }

        var imageListId = desiredPixels >= 64 ? ShilJumbo : desiredPixels >= 48 ? ShilExtraLarge : ShilLarge;
        var imageListGuid = typeof(IImageList).GUID;
        var hr = SHGetImageList(imageListId, ref imageListGuid, out var imageList);
        if (hr != 0 || imageList is null)
        {
            return null;
        }

        try
        {
            imageList.GetIcon(info.IconIndex, IldTransparent, out var iconHandle);
            if (iconHandle == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                using var icon = Icon.FromHandle(iconHandle);
                return (Icon)icon.Clone();
            }
            finally
            {
                DestroyIcon(iconHandle);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(imageList);
        }
    }

    public string ResolveIconSourcePath(string path)
    {
        if (string.Equals(Path.GetExtension(path), ".url", StringComparison.OrdinalIgnoreCase))
        {
            var steamShortcut = SteamUrlShortcut.TryRead(path);
            if (!string.IsNullOrWhiteSpace(steamShortcut?.IconFile) && File.Exists(steamShortcut.IconFile))
            {
                return steamShortcut.IconFile;
            }

            return path;
        }

        if (!string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        if (!File.Exists(path))
        {
            return path;
        }

        try
        {
            var shellLinkType = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))
                ?? throw new COMException("无法创建 ShellLink COM 类型。");
            var shellLink = (IShellLinkW)Activator.CreateInstance(shellLinkType)!;
            var persistFile = (IPersistFile)shellLink;
            persistFile.Load(path, 0);

            var iconPath = new StringBuilder(260);
            shellLink.GetIconLocation(iconPath, iconPath.Capacity, out _);
            var resolvedIconPath = iconPath.ToString();
            if (!string.IsNullOrWhiteSpace(resolvedIconPath) && File.Exists(resolvedIconPath))
            {
                return resolvedIconPath;
            }

            var targetPath = new StringBuilder(260);
            shellLink.GetPath(targetPath, targetPath.Capacity, IntPtr.Zero, 0);
            var resolvedTargetPath = targetPath.ToString();
            return string.IsNullOrWhiteSpace(resolvedTargetPath) ? path : resolvedTargetPath;
        }
        catch (COMException)
        {
            return path;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string path,
        uint fileAttributes,
        ref ShFileInfo fileInfo,
        uint fileInfoSize,
        uint flags);

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        IntPtr pidl,
        uint fileAttributes,
        ref ShFileInfo fileInfo,
        uint fileInfoSize,
        uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHParseDisplayName(
        string pszName,
        IntPtr pbc,
        out IntPtr ppidl,
        uint sfgaoIn,
        out uint psfgaoOut);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr iconHandle);

    [DllImport("shell32.dll", EntryPoint = "#727")]
    private static extern int SHGetImageList(
        int imageList,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IImageList? ppv);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr IconHandle;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [ComImport]
    [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageList
    {
        void Add(IntPtr hbmImage, IntPtr hbmMask, out int pi);
        void ReplaceIcon(int i, IntPtr hicon, out int pi);
        void SetOverlayImage(int iImage, int iOverlay);
        void Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
        void AddMasked(IntPtr hbmImage, int crMask, out int pi);
        void Draw(IntPtr pimldp);
        void Remove(int i);
        void GetIcon(int i, int flags, out IntPtr picon);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath(
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file,
            int maxPath,
            IntPtr findData,
            uint flags);

        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int maxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int maxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int maxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCommand);
        void SetShowCmd(int showCommand);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int iconPathSize, out int iconIndex);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pathRelative, uint reserved);
        void Resolve(IntPtr windowHandle, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid classId);
        void IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, bool remember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
    }
}
