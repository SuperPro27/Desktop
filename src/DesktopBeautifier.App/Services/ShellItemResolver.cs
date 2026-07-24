using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public interface IShellItemResolver
{
    bool TryResolve(ShellItemIdentity identity, out ResolvedShellItem? item);
    ShellItemIdentity Normalize(ShellItemIdentity identity);
}

public sealed class ShellItemResolver : IShellItemResolver
{
    private const uint SigdnDesktopAbsoluteParsing = 0x80028000;

    public bool TryResolve(ShellItemIdentity identity, out ResolvedShellItem? item)
    {
        item = null;
        var parsingName = ResolveParsingName(identity);
        if (string.IsNullOrWhiteSpace(parsingName))
        {
            return false;
        }

        var attributes = 0u;
        if (SHParseDisplayName(parsingName, IntPtr.Zero, out var pidl, 0, out attributes) != 0 ||
            pidl == IntPtr.Zero)
        {
            return false;
        }

        var handle = new SafePidlHandle(pidl);
        try
        {
            var canonicalName = TryGetParsingName(pidl) ?? parsingName;
            var normalizedIdentity = new ShellItemIdentity
            {
                ParsingName = canonicalName,
                FileSystemPath = ResolveFileSystemPath(identity, canonicalName)
            };
            item = new ResolvedShellItem(normalizedIdentity, handle);
            handle = null!;
            return true;
        }
        finally
        {
            handle?.Dispose();
        }
    }

    public ShellItemIdentity Normalize(ShellItemIdentity identity)
    {
        if (TryResolve(identity, out var resolved) && resolved is not null)
        {
            using (resolved)
            {
                return resolved.Identity.Clone();
            }
        }

        var parsingName = ResolveParsingName(identity);
        return new ShellItemIdentity
        {
            ParsingName = parsingName,
            FileSystemPath = string.IsNullOrWhiteSpace(identity.FileSystemPath)
                ? null
                : identity.FileSystemPath
        };
    }

    private static string ResolveParsingName(ShellItemIdentity identity)
    {
        if (!string.IsNullOrWhiteSpace(identity.ParsingName))
        {
            return identity.ParsingName;
        }

        return identity.FileSystemPath ?? string.Empty;
    }

    private static string? ResolveFileSystemPath(ShellItemIdentity identity, string canonicalName)
    {
        if (!string.IsNullOrWhiteSpace(identity.FileSystemPath))
        {
            return identity.FileSystemPath;
        }

        return Path.IsPathFullyQualified(canonicalName) ? canonicalName : null;
    }

    private static string? TryGetParsingName(IntPtr pidl)
    {
        var namePointer = IntPtr.Zero;
        try
        {
            if (SHGetNameFromIDList(pidl, SigdnDesktopAbsoluteParsing, out namePointer) != 0 ||
                namePointer == IntPtr.Zero)
            {
                return null;
            }

            return Marshal.PtrToStringUni(namePointer);
        }
        finally
        {
            if (namePointer != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(namePointer);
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
    private static extern int SHGetNameFromIDList(
        IntPtr pidl,
        uint sigdnName,
        out IntPtr ppszName);
}

public sealed class ResolvedShellItem : IDisposable
{
    public ResolvedShellItem(ShellItemIdentity identity, SafePidlHandle pidl)
    {
        Identity = identity;
        Pidl = pidl;
    }

    public ShellItemIdentity Identity { get; }
    public SafePidlHandle Pidl { get; }

    public void Dispose()
    {
        Pidl.Dispose();
    }
}

public sealed class SafePidlHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafePidlHandle()
        : base(true)
    {
    }

    public SafePidlHandle(IntPtr handle)
        : base(true)
    {
        SetHandle(handle);
    }

    protected override bool ReleaseHandle()
    {
        Marshal.FreeCoTaskMem(handle);
        return true;
    }
}

public static class ShellItemIdentityComparer
{
    public static ShellItemIdentity Ensure(FenceItemConfig item)
    {
        if (string.IsNullOrWhiteSpace(item.ShellIdentity.ParsingName) &&
            !string.IsNullOrWhiteSpace(item.Path))
        {
            item.ShellIdentity = ShellItemIdentity.FromFileSystemPath(item.Path);
        }

        return item.ShellIdentity;
    }

    public static string EffectiveName(FenceItemConfig item)
    {
        return EffectiveName(Ensure(item));
    }

    public static bool Equals(ShellItemIdentity? left, ShellItemIdentity? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        var leftName = EffectiveName(left);
        var rightName = EffectiveName(right);
        return string.Equals(leftName, rightName, StringComparison.OrdinalIgnoreCase);
    }

    public static string EffectiveName(ShellItemIdentity identity)
    {
        return !string.IsNullOrWhiteSpace(identity.ParsingName)
            ? identity.ParsingName
            : identity.FileSystemPath ?? string.Empty;
    }
}
