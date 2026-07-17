using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DesktopBeautifier.Services;

public sealed class ColdStartAcceptanceRecorder
{
    private readonly string _armPath;
    private readonly string _resultPath;
    private readonly DateTimeOffset _startedAt;
    private readonly bool _active;
    private bool _completed;

    private ColdStartAcceptanceRecorder(string directory)
    {
        _armPath = Path.Combine(directory, "cold-start-acceptance.arm");
        _resultPath = Path.Combine(directory, "cold-start-acceptance.json");
        _startedAt = DateTimeOffset.UtcNow;
        _active = IsArmedForCurrentBoot(_armPath);
    }

    public static ColdStartAcceptanceRecorder CreateDefault()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopBeautifier");
        return new ColdStartAcceptanceRecorder(directory);
    }

    public void CompleteIfReady(
        DesktopFenceRuntimeCoordinator runtime,
        int fenceCount,
        int memberCount)
    {
        if (!_active || _completed || !runtime.IsReady)
        {
            return;
        }

        try
        {
            var result = new
            {
                startedAt = _startedAt,
                readyAt = DateTimeOffset.UtcNow,
                elapsedMilliseconds = (long)(DateTimeOffset.UtcNow - _startedAt).TotalMilliseconds,
                runtime.ConnectionAttemptCount,
                runtime.ExplorerInstanceId,
                fenceCount,
                memberCount,
                succeeded = fenceCount > 0 && memberCount > 0
            };
            var tempPath = _resultPath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(result, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
            File.Move(tempPath, _resultPath, overwrite: true);
            File.Delete(_armPath);
            _completed = true;
        }
        catch
        {
            // 验收记录失败不能影响桌面运行。
        }
    }

    private static bool IsArmedForCurrentBoot(string armPath)
    {
        try
        {
            if (!File.Exists(armPath) ||
                !long.TryParse(File.ReadAllText(armPath), out var armedBootTicks))
            {
                return false;
            }

            return Math.Abs(GetBootSessionTicks() - armedBootTicks) > TimeSpan.FromMinutes(2).Ticks;
        }
        catch
        {
            return false;
        }
    }

    private static long GetBootSessionTicks()
    {
        try
        {
            var status = NtQuerySystemInformation(
                3,
                out var information,
                Marshal.SizeOf<SystemTimeOfDayInformation>(),
                out _);
            if (status >= 0 && information.BootTime > 0)
            {
                return information.BootTime;
            }
        }
        catch
        {
        }

        var approximateBoot = DateTimeOffset.UtcNow -
            TimeSpan.FromMilliseconds(Environment.TickCount64);
        return approximateBoot.UtcDateTime.ToFileTimeUtc();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTimeOfDayInformation
    {
        public long BootTime;
        public long CurrentTime;
        public long TimeZoneBias;
        public uint TimeZoneId;
        public uint Reserved;
        public ulong BootTimeBias;
        public ulong SleepTimeBias;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(
        int systemInformationClass,
        out SystemTimeOfDayInformation systemInformation,
        int systemInformationLength,
        out int returnLength);
}
