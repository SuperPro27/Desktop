using System.IO;
using System.Text.Json;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;

    public ConfigStore(string configPath)
    {
        _configPath = configPath;
    }

    public static ConfigStore CreateDefault()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new ConfigStore(Path.Combine(appData, "DesktopBeautifier", "config.json"));
    }

    public async Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);

        if (!File.Exists(_configPath))
        {
            var defaultConfig = AppConfig.CreateDefault();
            await SaveAsync(defaultConfig, cancellationToken);
            return defaultConfig;
        }

        try
        {
            return await LoadFromPathAsync(_configPath, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or JsonException or NotSupportedException)
        {
            var backupPath = GetBackupPath();
            if (File.Exists(backupPath))
            {
                try
                {
                    var backupConfig = await LoadFromPathAsync(backupPath, cancellationToken);
                    File.Copy(backupPath, _configPath, overwrite: true);
                    return backupConfig;
                }
                catch (Exception backupEx) when (backupEx is IOException or JsonException or NotSupportedException)
                {
                }
            }

            var defaultConfig = AppConfig.CreateDefault();
            await SaveAsync(defaultConfig, cancellationToken);
            return defaultConfig;
        }
    }

    public async Task SaveAsync(AppConfig config, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        var tempPath = _configPath + ".tmp";
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, config, JsonOptions, cancellationToken);
            }

            File.Copy(tempPath, _configPath, overwrite: true);
            File.Copy(_configPath, GetBackupPath(), overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    private async Task<AppConfig> LoadFromPathAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var config = await JsonSerializer.DeserializeAsync<AppConfig>(stream, JsonOptions, cancellationToken);
        return config ?? AppConfig.CreateDefault();
    }

    private string GetBackupPath()
    {
        return _configPath + ".bak";
    }
}
