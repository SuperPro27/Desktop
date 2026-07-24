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

    public string NativeLayoutImportBackupPath => _configPath + ".pre-native-layout-import.bak";

    public bool EnsureNativeLayoutImportBackup()
    {
        try
        {
            if (!File.Exists(_configPath) || File.Exists(NativeLayoutImportBackupPath))
            {
                return File.Exists(NativeLayoutImportBackupPath);
            }

            File.Copy(_configPath, NativeLayoutImportBackupPath, overwrite: false);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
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
            var result = await LoadFromPathAsync(_configPath, cancellationToken);
            if (result.Migrated)
            {
                await SaveAsync(result.Config, cancellationToken);
            }

            return result.Config;
        }
        catch (Exception ex) when (ex is IOException or JsonException or NotSupportedException)
        {
            var backupPath = GetBackupPath();
            if (File.Exists(backupPath))
            {
                try
                {
                    var result = await LoadFromPathAsync(backupPath, cancellationToken);
                    await SaveInternalAsync(
                        result.Config,
                        preserveExistingAsBackup: false,
                        cancellationToken);
                    return result.Config;
                }
                catch (Exception backupEx) when (backupEx is IOException or JsonException or NotSupportedException)
                {
                }
            }

            var defaultConfig = AppConfig.CreateDefault();
            await SaveInternalAsync(
                defaultConfig,
                preserveExistingAsBackup: false,
                cancellationToken);
            return defaultConfig;
        }
    }

    public async Task SaveAsync(AppConfig config, CancellationToken cancellationToken = default)
    {
        await SaveInternalAsync(config, preserveExistingAsBackup: true, cancellationToken);
    }

    private async Task SaveInternalAsync(
        AppConfig config,
        bool preserveExistingAsBackup,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        var tempPath = _configPath + ".tmp";
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, config, JsonOptions, cancellationToken);
            }

            var backupPath = GetBackupPath();
            if (preserveExistingAsBackup && File.Exists(_configPath))
            {
                File.Copy(_configPath, backupPath, overwrite: true);
            }

            File.Move(tempPath, _configPath, overwrite: true);
            if (!File.Exists(backupPath))
            {
                File.Copy(_configPath, backupPath, overwrite: true);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    private async Task<(AppConfig Config, bool Migrated)> LoadFromPathAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var config = await JsonSerializer.DeserializeAsync<AppConfig>(stream, JsonOptions, cancellationToken);
        config ??= AppConfig.CreateDefault();
        var migrated = AppConfigMigrator.Migrate(config);
        return (config, migrated);
    }

    private string GetBackupPath()
    {
        return _configPath + ".bak";
    }
}
