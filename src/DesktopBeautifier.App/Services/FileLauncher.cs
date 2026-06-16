using System.Diagnostics;
using System.IO;

namespace DesktopBeautifier.Services;

public sealed class FileLauncher
{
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
