using System.Runtime.InteropServices;

namespace DesktopBeautifier.Services;

public interface IShellItemInteractionService
{
    bool InvokeDefault(string parsingIdentity, IntPtr owner = default);
}

public sealed class ShellItemInteractionService : IShellItemInteractionService
{
    private const uint SeeMaskIdList = 0x00000004;
    private const uint SeeMaskNoAsync = 0x00000100;
    private const int SwShowNormal = 1;

    public bool InvokeDefault(string parsingIdentity, IntPtr owner = default)
    {
        if (string.IsNullOrWhiteSpace(parsingIdentity)) return false;
        var pidl = IntPtr.Zero;
        try
        {
            var attributes = 0u;
            if (SHParseDisplayName(parsingIdentity, IntPtr.Zero, out pidl, 0, out attributes) != 0 ||
                pidl == IntPtr.Zero)
            {
                return false;
            }

            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(),
                fMask = SeeMaskIdList | SeeMaskNoAsync,
                hwnd = owner,
                lpIDList = pidl,
                nShow = SwShowNormal
            };
            return ShellExecuteEx(ref info);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string? lpVerb;
        public string? lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIconOrMonitor;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHParseDisplayName(
        string pszName,
        IntPtr pbc,
        out IntPtr ppidl,
        uint sfgaoIn,
        out uint psfgaoOut);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO pExecInfo);
}
