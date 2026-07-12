using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DesktopBeautifier.Services;

public readonly record struct DesktopIconCrashRecoveryCommand(int OwnerProcessId, string StatePath)
{
    public const string SwitchName = "--restore-desktop-icons-when-owner-exits";

    public static bool TryParse(string[] args, out DesktopIconCrashRecoveryCommand command)
    {
        command = default;
        if (args.Length != 3 ||
            !string.Equals(args[0], SwitchName, StringComparison.OrdinalIgnoreCase) ||
            !int.TryParse(args[1], out var processId) ||
            processId <= 0 ||
            string.IsNullOrWhiteSpace(args[2]))
        {
            return false;
        }

        command = new DesktopIconCrashRecoveryCommand(processId, args[2]);
        return true;
    }

    public string ToArguments()
    {
        return $"{SwitchName} {OwnerProcessId} \"{StatePath.Replace("\"", "\\\"")}\"";
    }
}

public sealed class DesktopIconCrashRecoveryLauncher
{
    private readonly Func<string?> _getExecutablePath;
    private readonly Func<ProcessStartInfo, bool> _startProcess;

    public DesktopIconCrashRecoveryLauncher()
        : this(() => Environment.ProcessPath, StartProcess)
    {
    }

    public DesktopIconCrashRecoveryLauncher(
        Func<string?> getExecutablePath,
        Func<ProcessStartInfo, bool> startProcess)
    {
        _getExecutablePath = getExecutablePath;
        _startProcess = startProcess;
    }

    public bool Start(int ownerProcessId, string statePath)
    {
        var executablePath = _getExecutablePath();
        if (string.IsNullOrWhiteSpace(executablePath) || ownerProcessId <= 0 || string.IsNullOrWhiteSpace(statePath))
        {
            return false;
        }

        var command = new DesktopIconCrashRecoveryCommand(ownerProcessId, statePath);
        try
        {
            return _startProcess(new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = command.ToArguments(),
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch
        {
            return false;
        }
    }

    private static bool StartProcess(ProcessStartInfo info)
    {
        using var process = Process.Start(info);
        return process is not null;
    }
}

public sealed class DesktopIconCrashRecoveryRunner
{
    private readonly DesktopIconVisibilityService _visibility;

    public DesktopIconCrashRecoveryRunner(DesktopIconVisibilityService visibility)
    {
        _visibility = visibility;
    }

    public void Run(DesktopIconCrashRecoveryCommand command)
    {
        WaitForOwnerExit(command.OwnerProcessId);
        DesktopViewRefreshService.TryRefresh();
        var guard = new DesktopIconSessionGuard(command.StatePath);
        if (!guard.HasOpenSession)
        {
            return;
        }

        _visibility.TrySetVisible(true);
        guard.Clear();
    }

    private static void WaitForOwnerExit(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            process.WaitForExit();
        }
        catch (ArgumentException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }
}

public static class DesktopViewRefreshService
{
    private const uint ShcneUpdateDir = 0x00001000;
    private const uint ShcnfPathW = 0x0005;

    public static bool TryRefresh()
    {
        try
        {
            foreach (var path in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            }.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                SHChangeNotify(ShcneUpdateDir, ShcnfPathW, path, IntPtr.Zero);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(uint eventId, uint flags, string item1, IntPtr item2);
}
