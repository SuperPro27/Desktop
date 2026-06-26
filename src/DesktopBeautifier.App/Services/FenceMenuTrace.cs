using System.IO;

namespace DesktopBeautifier.Services;

public static class FenceMenuTrace
{
    private static readonly object Gate = new();
    private static bool _enabled;
    private static string? _directoryOverride;

    public static void Configure(bool enabled, string? directory = null)
    {
        lock (Gate)
        {
            _enabled = enabled;
            _directoryOverride = directory;
        }
    }

    public static void Write(string message)
    {
        string? directory;
        lock (Gate)
        {
            if (!_enabled)
            {
                return;
            }

            directory = _directoryOverride;
        }

        try
        {
            directory ??= Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DesktopBeautifier");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "fence-menu-current.log"),
                $"{DateTime.Now:O} {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
