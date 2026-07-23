using System.IO;
using System.Text.Json;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public enum ConfigSaveReason
{
    Automatic = 0,
    MonitorTopology = 1,
    UserPreference = 2,
    UserFenceLayout = 3,
    UserMembershipChange = 4,
    UserDeleteFence = 5,
    UserResetLayout = 6,
    Migration = 7,
    Recovery = 8,
    InitialCreate = 9
}

public sealed class ConfigSafetyException(string message) : InvalidOperationException(message);

public sealed class ConfigStore
{
    private const int HistoryLimit = 10;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PersistedShape? _lastPersistedShape;

    public ConfigStore(string configPath)
    {
        _configPath = configPath;
    }

    public long Revision { get; private set; }
    public string? RecoverySource { get; private set; }

    public static ConfigStore CreateDefault()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new ConfigStore(Path.Combine(appData, "DesktopBeautifier", "config.json"));
    }

    public async Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
            RecoverySource = null;
            var candidates = EnumerateLoadCandidates().ToList();
            foreach (var candidate in candidates)
            {
                if (!File.Exists(candidate))
                {
                    continue;
                }

                try
                {
                    var result = await LoadFromPathAsync(candidate, cancellationToken);
                    _lastPersistedShape = PersistedShape.From(result.Config);
                    Revision++;
                    if (!string.Equals(candidate, _configPath, StringComparison.OrdinalIgnoreCase))
                    {
                        RecoverySource = candidate;
                    }

                    if (result.Migrated && string.Equals(candidate, _configPath, StringComparison.OrdinalIgnoreCase))
                    {
                        await SaveCoreAsync(result.Config, ConfigSaveReason.Migration, cancellationToken);
                    }

                    return result.Config;
                }
                catch (Exception ex) when (ex is IOException or JsonException or NotSupportedException)
                {
                    // 继续尝试下一份有效快照，绝不在读取失败时覆盖原文件。
                }
            }

            var defaultConfig = AppConfig.CreateDefault();
            _lastPersistedShape = PersistedShape.From(defaultConfig);
            if (!File.Exists(_configPath))
            {
                await SaveCoreAsync(defaultConfig, ConfigSaveReason.InitialCreate, cancellationToken);
            }
            else
            {
                defaultConfig.Fences.Clear();
                _lastPersistedShape = PersistedShape.From(defaultConfig);
                RecoverySource = "memory-default";
            }

            return defaultConfig;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(
        AppConfig config,
        ConfigSaveReason reason = ConfigSaveReason.Automatic,
        long? expectedRevision = null,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (expectedRevision is not null && expectedRevision.Value != Revision)
            {
                throw new ConfigSafetyException(
                    $"配置 revision 已变化，期望 {expectedRevision.Value}，实际 {Revision}。");
            }

            ValidateTransition(config, reason);
            await SaveCoreAsync(config, reason, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveCoreAsync(
        AppConfig config,
        ConfigSaveReason reason,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        var tempPath = _configPath + ".tmp";
        try
        {
            await using (var stream = new FileStream(
                tempPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, config, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            _ = await LoadFromPathAsync(tempPath, cancellationToken);
            if (File.Exists(_configPath))
            {
                var previousPath = GetBackupPath();
                File.Copy(_configPath, previousPath, overwrite: true);
                WriteHistorySnapshot(_configPath);
                File.Replace(tempPath, _configPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, _configPath);
            }

            File.Copy(_configPath, GetLastKnownGoodPath(), overwrite: true);
            _lastPersistedShape = PersistedShape.From(config);
            Revision++;
            RecoverySource = reason == ConfigSaveReason.Recovery ? _configPath : null;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    private void ValidateTransition(AppConfig config, ConfigSaveReason reason)
    {
        var previous = _lastPersistedShape;
        if (previous is null)
        {
            return;
        }

        if (reason == ConfigSaveReason.UserMembershipChange && HasFenceGeometryChanges(previous, PersistedShape.From(config)))
        {
            RevertFenceGeometryToPersistedShape(config, previous);
        }

        var next = PersistedShape.From(config);
        var mayRemoveFences = reason is ConfigSaveReason.UserDeleteFence or
            ConfigSaveReason.UserResetLayout or ConfigSaveReason.Recovery;
        var mayRemoveMembers = reason is ConfigSaveReason.UserMembershipChange or
            ConfigSaveReason.UserDeleteFence or ConfigSaveReason.UserResetLayout or
            ConfigSaveReason.Recovery;
        var mayChangeMembership = reason is ConfigSaveReason.UserMembershipChange or
            ConfigSaveReason.UserDeleteFence or ConfigSaveReason.UserResetLayout or
            ConfigSaveReason.Migration or ConfigSaveReason.Recovery or
            ConfigSaveReason.InitialCreate;
        var mayChangeFenceGeometry = reason is ConfigSaveReason.UserFenceLayout or
            ConfigSaveReason.UserResetLayout or ConfigSaveReason.Migration or
            ConfigSaveReason.Recovery or ConfigSaveReason.InitialCreate;

        if (previous.FenceCount > 0 && next.FenceCount == 0 && !mayRemoveFences)
        {
            throw new ConfigSafetyException("非用户删除操作试图清空全部分区，已拒绝保存。");
        }

        if (next.FenceCount < previous.FenceCount && !mayRemoveFences)
        {
            throw new ConfigSafetyException("非用户删除操作试图减少分区数量，已拒绝保存。");
        }

        if (next.MemberCount < previous.MemberCount && !mayRemoveMembers)
        {
            throw new ConfigSafetyException("非成员事务试图减少分区成员，已拒绝保存。");
        }

        if (!mayChangeMembership && HasMembershipChanges(previous, next))
        {
            throw new ConfigSafetyException("非成员事务试图改变分区成员关系或顺序，已拒绝保存。");
        }

        if (!mayChangeFenceGeometry && HasFenceGeometryChanges(previous, next))
        {
            throw new ConfigSafetyException($"保存原因 {reason} 无权修改分区位置或尺寸，已拒绝保存。");
        }
    }

    private static void RevertFenceGeometryToPersistedShape(AppConfig config, PersistedShape previous)
    {
        foreach (var fence in config.Fences)
        {
            if (previous.GeometryByFence.TryGetValue(fence.Id, out var geo))
            {
                fence.MonitorId = geo.MonitorId;
                fence.X = geo.X;
                fence.Y = geo.Y;
                fence.Width = geo.Width;
                fence.Height = geo.Height;
            }
        }
    }

    private static bool HasMembershipChanges(PersistedShape previous, PersistedShape next)
    {
        foreach (var pair in previous.MembershipByFence)
        {
            if (next.MembershipByFence.TryGetValue(pair.Key, out var nextSignature) &&
                !string.Equals(pair.Value, nextSignature, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return next.MembershipByFence.Keys
            .Except(previous.MembershipByFence.Keys, StringComparer.OrdinalIgnoreCase)
            .Any(id => next.MembershipByFence[id].Length > 0);
    }

    private static bool HasFenceGeometryChanges(PersistedShape previous, PersistedShape next)
    {
        foreach (var pair in previous.GeometryByFence)
        {
            if (next.GeometryByFence.TryGetValue(pair.Key, out var nextGeometry) &&
                !pair.Value.NearlyEquals(nextGeometry))
            {
                return true;
            }
        }

        return false;
    }

    private IEnumerable<string> EnumerateLoadCandidates()
    {
        yield return _configPath;
        yield return GetBackupPath();
        yield return GetLastKnownGoodPath();
        foreach (var path in EnumerateHistorySnapshots())
        {
            yield return path;
        }
    }

    private IEnumerable<string> EnumerateHistorySnapshots()
    {
        var directory = GetHistoryDirectory();
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "config-*.json")
                .OrderByDescending(File.GetLastWriteTimeUtc)
            : [];
    }

    private void WriteHistorySnapshot(string sourcePath)
    {
        var directory = GetHistoryDirectory();
        Directory.CreateDirectory(directory);
        var snapshotPath = Path.Combine(
            directory,
            $"config-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}.json");
        File.Copy(sourcePath, snapshotPath, overwrite: false);
        foreach (var stale in Directory.EnumerateFiles(directory, "config-*.json")
                     .OrderByDescending(File.GetLastWriteTimeUtc)
                     .Skip(HistoryLimit))
        {
            File.Delete(stale);
        }
    }

    private async Task<(AppConfig Config, bool Migrated)> LoadFromPathAsync(
        string path,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var config = await JsonSerializer.DeserializeAsync<AppConfig>(stream, JsonOptions, cancellationToken);
        if (config is null)
        {
            throw new JsonException("配置内容为空。");
        }

        var migrated = AppConfigMigrator.Migrate(config);
        return (config, migrated);
    }

    private string GetBackupPath() => _configPath + ".bak";

    private string GetLastKnownGoodPath() => _configPath + ".last-known-good";

    private string GetHistoryDirectory() => Path.Combine(Path.GetDirectoryName(_configPath)!, "history");

    private sealed record PersistedShape(
        int FenceCount,
        int MemberCount,
        IReadOnlyDictionary<string, string> MembershipByFence,
        IReadOnlyDictionary<string, FenceGeometry> GeometryByFence)
    {
        public static PersistedShape From(AppConfig config) => new(
            config.Fences.Count,
            config.Fences.Sum(fence => fence.Items.Count),
            config.Fences.ToDictionary(
                fence => fence.Id,
                fence => string.Join(
                    "|",
                    fence.Items
                        .OrderBy(item => item.ManualOrder)
                        .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                        .Select(item => item.Id)),
                StringComparer.OrdinalIgnoreCase),
            config.Fences.ToDictionary(
                fence => fence.Id,
                fence => new FenceGeometry(
                    fence.MonitorId,
                    fence.X,
                    fence.Y,
                    fence.Width,
                    fence.Height),
                StringComparer.OrdinalIgnoreCase));
    }

    private sealed record FenceGeometry(
        string MonitorId,
        double X,
        double Y,
        double Width,
        double Height)
    {
        public bool NearlyEquals(FenceGeometry other) =>
            string.Equals(MonitorId, other.MonitorId, StringComparison.OrdinalIgnoreCase) &&
            Math.Abs(X - other.X) < 0.01 &&
            Math.Abs(Y - other.Y) < 0.01 &&
            Math.Abs(Width - other.Width) < 0.01 &&
            Math.Abs(Height - other.Height) < 0.01;
    }
}
