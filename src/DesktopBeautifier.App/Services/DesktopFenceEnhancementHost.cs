using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace DesktopBeautifier.Services;

public interface IDesktopFenceEnhancementHost : IDisposable
{
    bool IsActive { get; }
    string? LastError { get; }
    bool Start(string mode);
    bool Heartbeat();
    bool ApplyHiddenMembers(IReadOnlyCollection<string> identities);
    NativeFenceApplyResult ApplyMemberLayout(NativeFenceLayoutState state);
    void RestoreAllIcons();
    void Stop();
}

public sealed class DesktopFenceEnhancementHost : IDesktopFenceEnhancementHost
{
    private readonly string _hostPath;
    private readonly string _statePath;
    private readonly Func<IReadOnlyList<string>, bool> _run;
    private readonly Func<string, string?> _send;
    private long _lastAppliedGeneration;

    public DesktopFenceEnhancementHost()
        : this(
            Path.Combine(AppContext.BaseDirectory, "native", "DesktopFenceTapHost.exe"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DesktopBeautifier",
                "native-fence-members.txt"),
            null)
    {
    }

    public DesktopFenceEnhancementHost(
        string hostPath,
        string statePath,
        Func<IReadOnlyList<string>, bool>? run)
    {
        _hostPath = hostPath;
        _statePath = statePath;
        _run = run ?? RunProcess;
        _send = run is null
            ? SendPipeCommand
            : command => run(command.Split(' ', 2).ToList()) ? "ok" : null;
    }

    public bool IsActive { get; private set; }
    public string? LastError { get; private set; }

    public bool Start(string mode)
    {
        Stop();
        if (!string.Equals(mode, "experimental", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(mode, "on", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(mode, "native-layout", StringComparison.OrdinalIgnoreCase))
        {
            LastError = null;
            return false;
        }

        if (!_run(["status"]) || !_run(["watchpid", Environment.ProcessId.ToString()]))
        {
            LastError = "DesktopFenceTap 无法连接 Explorer 桌面线程。";
            return false;
        }

        IsActive = true;
        _lastAppliedGeneration = 0;
        LastError = null;
        return true;
    }

    public bool Heartbeat()
    {
        if (!IsActive || !_run(["status"]))
        {
            LastError = "DesktopFenceTap 心跳失败，已恢复普通 Explorer 桌面。";
            RestoreAllIcons();
            return false;
        }

        LastError = null;
        return true;
    }

    public bool ApplyHiddenMembers(IReadOnlyCollection<string> memberIdentities)
    {
        if (!IsActive)
        {
            LastError = "DesktopFenceTap 尚未启动。";
            return false;
        }

        var identities = memberIdentities
            .Select(NativeDesktopIdentity.Normalize)
            .Where(identity => identity.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(identity => identity, StringComparer.OrdinalIgnoreCase)
            .ToList();
        try
        {
            var directory = Path.GetDirectoryName(_statePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var temporaryPath = _statePath + ".tmp";
            File.WriteAllLines(temporaryPath, identities, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryPath, _statePath, overwrite: true);
        }
        catch (Exception ex)
        {
            LastError = $"无法写入 DesktopFenceTap 成员状态：{ex.Message}";
            return false;
        }

        if (!_run(["apply", _statePath]))
        {
            LastError = "DesktopFenceTap 拒绝应用成员显隐集合。";
            return false;
        }

        LastError = null;
        return true;
    }

    public NativeFenceApplyResult ApplyMemberLayout(NativeFenceLayoutState state)
    {
        if (!IsActive)
        {
            return NativeFenceApplyResult.Failure(state.Generation, state.PlacementCount, "DesktopFenceTap 尚未启动。");
        }

        if (state.Generation <= _lastAppliedGeneration)
        {
            LastError = $"DesktopFenceTap 拒绝过期布局 generation={state.Generation}。";
            return NativeFenceApplyResult.Failure(state.Generation, state.PlacementCount, LastError);
        }

        try
        {
            var directory = Path.GetDirectoryName(_statePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var layoutPath = _statePath + ".layout";
            var temporaryPath = layoutPath + ".tmp";
            File.WriteAllLines(temporaryPath, NativeFenceLayoutStateSerializer.Serialize(state), new UTF8Encoding(false));
            File.Move(temporaryPath, layoutPath, overwrite: true);
            var reply = _send($"layout {layoutPath}");
            if (reply is null)
            {
                LastError = "DesktopFenceTap 未返回成员布局结果。";
                return NativeFenceApplyResult.Failure(state.Generation, state.PlacementCount, LastError);
            }

            if (reply == "ok")
            {
                reply = $"ok {state.Generation} {state.PlacementCount} {state.PlacementCount} {state.PlacementCount}";
            }
            var result = NativeFenceLayoutStateSerializer.ParseReply(reply, state);
            if (result.Succeeded)
            {
                _lastAppliedGeneration = state.Generation;
            }
            LastError = result.Succeeded ? null : result.Error;
            return result;
        }
        catch (Exception ex)
        {
            LastError = $"无法应用 DesktopFenceTap 成员布局：{ex.Message}";
            return NativeFenceApplyResult.Failure(state.Generation, state.PlacementCount, LastError);
        }
    }

    public void RestoreAllIcons()
    {
        if (IsActive)
        {
            _ = _run(["restore"]);
        }
    }

    public void Stop()
    {
        if (IsActive)
        {
            _ = _run(["restore"]);
            _ = _run(["stop"]);
        }
        IsActive = false;
        _lastAppliedGeneration = 0;
    }

    public void Dispose()
    {
        Stop();
    }

    private bool RunProcess(IReadOnlyList<string> arguments)
    {
        if (!File.Exists(_hostPath))
        {
            return false;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _hostPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo);
            if (process is null || !process.WaitForExit(7000))
            {
                try
                {
                    process?.Kill(entireProcessTree: true);
                }
                catch
                {
                }
                return false;
            }

            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static string? SendPipeCommand(string command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(
                ".",
                "DesktopBeautifier.DesktopFenceTap",
                PipeDirection.InOut,
                PipeOptions.None);
            pipe.Connect(1500);
            pipe.ReadMode = PipeTransmissionMode.Message;
            var request = Encoding.Unicode.GetBytes(command);
            pipe.Write(request, 0, request.Length);
            pipe.Flush();

            var buffer = new byte[4096];
            using var reply = new MemoryStream();
            do
            {
                var read = pipe.Read(buffer, 0, buffer.Length);
                if (read <= 0)
                {
                    break;
                }
                reply.Write(buffer, 0, read);
            }
            while (!pipe.IsMessageComplete);
            return Encoding.Unicode.GetString(reply.ToArray());
        }
        catch
        {
            return null;
        }
    }
}

public sealed class FailSoftDesktopFenceEnhancementHost : IDesktopFenceEnhancementHost
{
    public bool IsActive => false;
    public string? LastError { get; private set; }

    public bool Start(string mode)
    {
        LastError = string.Equals(mode, "off", StringComparison.OrdinalIgnoreCase)
            ? null
            : "DesktopFenceTap 不可用，保持普通 Explorer 桌面。";
        return false;
    }

    public bool Heartbeat() => false;

    public bool ApplyHiddenMembers(IReadOnlyCollection<string> identities)
    {
        LastError = "DesktopFenceTap 不可用。";
        return false;
    }

    public NativeFenceApplyResult ApplyMemberLayout(NativeFenceLayoutState state) =>
        NativeFenceApplyResult.Failure(state.Generation, state.PlacementCount, "DesktopFenceTap 不可用。");

    public void RestoreAllIcons()
    {
    }

    public void Stop()
    {
    }

    public void Dispose()
    {
    }
}
