using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace DesktopBeautifier.Services;

public sealed record MonitorIdentity(
    string StableId,
    string RuntimeDeviceName,
    string IdentitySource,
    string FriendlyName);

public interface IMonitorIdentityProvider
{
    IReadOnlyDictionary<string, MonitorIdentity> GetActiveIdentities();
}

public sealed class MonitorIdentityService : IMonitorIdentityProvider
{
    private const uint QueryOnlyActivePaths = 0x00000002;
    private const int ErrorSuccess = 0;
    private const int ErrorInsufficientBuffer = 122;

    public IReadOnlyDictionary<string, MonitorIdentity> GetActiveIdentities()
    {
        try
        {
            return CaptureActiveIdentities();
        }
        catch (Exception ex) when (ex is InvalidOperationException or OverflowException or TypeLoadException)
        {
            return new Dictionary<string, MonitorIdentity>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static string CreateStableId(
        ushort manufacturerId,
        ushort productCodeId,
        string monitorDevicePath,
        string runtimeDeviceName)
    {
        var normalizedPath = (monitorDevicePath ?? string.Empty).Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(normalizedPath))
        {
            var fingerprint = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(normalizedPath)))[..16];
            return $"monitor:{manufacturerId:x4}:{productCodeId:x4}:{fingerprint}";
        }

        var normalizedRuntimeName = string.IsNullOrWhiteSpace(runtimeDeviceName)
            ? "unknown"
            : runtimeDeviceName.Trim().ToUpperInvariant();
        var fallback = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(normalizedRuntimeName)))[..16];
        return $"runtime:{fallback}";
    }

    private static IReadOnlyDictionary<string, MonitorIdentity> CaptureActiveIdentities()
    {
        var result = GetDisplayConfigBufferSizes(
            QueryOnlyActivePaths,
            out var pathCount,
            out var modeCount);
        if (result != ErrorSuccess)
        {
            return new Dictionary<string, MonitorIdentity>(StringComparer.OrdinalIgnoreCase);
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var paths = new DisplayConfigPathInfo[pathCount];
            var modes = new DisplayConfigModeInfo[modeCount];
            var currentPathCount = pathCount;
            var currentModeCount = modeCount;
            result = QueryDisplayConfig(
                QueryOnlyActivePaths,
                ref currentPathCount,
                paths,
                ref currentModeCount,
                modes,
                IntPtr.Zero);
            if (result == ErrorInsufficientBuffer)
            {
                result = GetDisplayConfigBufferSizes(
                    QueryOnlyActivePaths,
                    out pathCount,
                    out modeCount);
                if (result != ErrorSuccess)
                {
                    break;
                }

                continue;
            }

            if (result != ErrorSuccess)
            {
                break;
            }

            var identities = new Dictionary<string, MonitorIdentity>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in paths.Take(checked((int)currentPathCount)))
            {
                var source = DisplayConfigSourceDeviceName.Create(path.SourceInfo.AdapterId, path.SourceInfo.Id);
                if (DisplayConfigGetSourceDeviceInfo(ref source) != ErrorSuccess ||
                    string.IsNullOrWhiteSpace(source.ViewGdiDeviceName))
                {
                    continue;
                }

                var target = DisplayConfigTargetDeviceName.Create(path.TargetInfo.AdapterId, path.TargetInfo.Id);
                if (DisplayConfigGetTargetDeviceInfo(ref target) != ErrorSuccess)
                {
                    continue;
                }

                var stableId = CreateStableId(
                    target.EdidManufactureId,
                    target.EdidProductCodeId,
                    target.MonitorDevicePath,
                    source.ViewGdiDeviceName);
                var identitySource = string.IsNullOrWhiteSpace(target.MonitorDevicePath)
                    ? "runtime-device-name"
                    : "display-config-target";
                identities[source.ViewGdiDeviceName] = new MonitorIdentity(
                    stableId,
                    source.ViewGdiDeviceName,
                    identitySource,
                    target.MonitorFriendlyDeviceName ?? string.Empty);
            }

            return identities;
        }

        return new Dictionary<string, MonitorIdentity>(StringComparer.OrdinalIgnoreCase);
    }

    private enum DisplayConfigDeviceInfoType : uint
    {
        GetSourceName = 1,
        GetTargetName = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigDeviceInfoHeader
    {
        public DisplayConfigDeviceInfoType Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayConfigSourceDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string ViewGdiDeviceName;

        public static DisplayConfigSourceDeviceName Create(Luid adapterId, uint id)
        {
            return new DisplayConfigSourceDeviceName
            {
                Header = new DisplayConfigDeviceInfoHeader
                {
                    Type = DisplayConfigDeviceInfoType.GetSourceName,
                    Size = checked((uint)Marshal.SizeOf<DisplayConfigSourceDeviceName>()),
                    AdapterId = adapterId,
                    Id = id
                },
                ViewGdiDeviceName = string.Empty
            };
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayConfigTargetDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string MonitorFriendlyDeviceName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string MonitorDevicePath;

        public static DisplayConfigTargetDeviceName Create(Luid adapterId, uint id)
        {
            return new DisplayConfigTargetDeviceName
            {
                Header = new DisplayConfigDeviceInfoHeader
                {
                    Type = DisplayConfigDeviceInfoType.GetTargetName,
                    Size = checked((uint)Marshal.SizeOf<DisplayConfigTargetDeviceName>()),
                    AdapterId = adapterId,
                    Id = id
                },
                MonitorFriendlyDeviceName = string.Empty,
                MonitorDevicePath = string.Empty
            };
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathSourceInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigRational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathTargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public DisplayConfigRational RefreshRate;
        public uint ScanLineOrdering;

        [MarshalAs(UnmanagedType.Bool)]
        public bool TargetAvailable;

        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathInfo
    {
        public DisplayConfigPathSourceInfo SourceInfo;
        public DisplayConfigPathTargetInfo TargetInfo;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Explicit, Size = 48)]
    private struct DisplayConfigModeInfoUnion
    {
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigModeInfo
    {
        public uint InfoType;
        public uint Id;
        public Luid AdapterId;
        public DisplayConfigModeInfoUnion ModeInfo;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(
        uint flags,
        out uint numPathArrayElements,
        out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(
        uint flags,
        ref uint numPathArrayElements,
        [Out] DisplayConfigPathInfo[] pathInfoArray,
        ref uint numModeInfoArrayElements,
        [Out] DisplayConfigModeInfo[] modeInfoArray,
        IntPtr currentTopologyId);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int DisplayConfigGetSourceDeviceInfo(ref DisplayConfigSourceDeviceName requestPacket);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int DisplayConfigGetTargetDeviceInfo(ref DisplayConfigTargetDeviceName requestPacket);
}
