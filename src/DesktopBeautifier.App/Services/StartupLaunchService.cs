using Microsoft.Win32;

namespace DesktopBeautifier.Services;

public interface IStartupLaunchStore
{
    string? GetValue(string name);
    void SetValue(string name, string value);
    void DeleteValue(string name);
}

public sealed class StartupLaunchService
{
    public const string RunValueName = "DesktopBeautifier";

    private readonly IStartupLaunchStore _store;
    private readonly string _executablePath;

    public StartupLaunchService(IStartupLaunchStore store, string executablePath)
    {
        _store = store;
        _executablePath = executablePath;
    }

    public static StartupLaunchService CreateDefault()
    {
        return new StartupLaunchService(new RegistryStartupLaunchStore(), Environment.ProcessPath ?? string.Empty);
    }

    public bool IsEnabled()
    {
        return string.Equals(
            NormalizeCommand(_store.GetValue(RunValueName)),
            NormalizeCommand(FormatCommand(_executablePath)),
            StringComparison.OrdinalIgnoreCase);
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            _store.SetValue(RunValueName, FormatCommand(_executablePath));
            return;
        }

        _store.DeleteValue(RunValueName);
    }

    private static string FormatCommand(string executablePath)
    {
        return $"\"{executablePath}\"";
    }

    private static string NormalizeCommand(string? command)
    {
        return (command ?? string.Empty).Trim();
    }
}

public sealed class RegistryStartupLaunchStore : IStartupLaunchStore
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string? GetValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(name) as string;
    }

    public void SetValue(string name, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        key.SetValue(name, value, RegistryValueKind.String);
    }

    public void DeleteValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
