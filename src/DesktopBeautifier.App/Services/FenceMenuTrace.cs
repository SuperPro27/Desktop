using System.IO;

namespace DesktopBeautifier.Services;

public static class FenceMenuTrace
{
    public static void Write(string message)
    {
        try
        {
            var directory = Path.Combine(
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
