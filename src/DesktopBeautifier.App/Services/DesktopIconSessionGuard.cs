using System.IO;

namespace DesktopBeautifier.Services;

public sealed class DesktopIconSessionGuard
{
    private readonly string _statePath;

    public DesktopIconSessionGuard(string statePath)
    {
        _statePath = statePath;
    }

    public static DesktopIconSessionGuard CreateDefault()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new DesktopIconSessionGuard(Path.Combine(appData, "DesktopBeautifier", "desktop-icons-hidden.state"));
    }

    public bool HasOpenSession => File.Exists(_statePath);

    public string StatePath => _statePath;

    public void MarkHidden()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
            File.WriteAllText(_statePath, DateTimeOffset.Now.ToString("O"));
        }
        catch
        {
        }
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(_statePath))
            {
                File.Delete(_statePath);
            }
        }
        catch
        {
        }
    }

    public bool RecoverIfNeeded(Action restore)
    {
        if (!HasOpenSession)
        {
            return false;
        }

        restore();
        Clear();
        return true;
    }
}
