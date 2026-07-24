using System.Diagnostics;
using System.IO;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class FileLauncher
{
    private readonly IShellItemCommandService _shellCommands;

    public FileLauncher(IShellItemCommandService? shellCommands = null)
    {
        _shellCommands = shellCommands ?? new ShellItemCommandService();
    }

    public void Open(ShellItemIdentity identity, IntPtr owner = default)
    {
        if (_shellCommands.InvokeDefault(identity, owner))
        {
            return;
        }

        Open(identity.FileSystemPath ?? identity.ParsingName);
    }

    public void Open(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }
}
