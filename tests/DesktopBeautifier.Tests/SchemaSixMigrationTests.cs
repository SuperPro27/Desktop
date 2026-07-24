using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SchemaSixMigrationTests
{
    [Fact]
    public void Migrate_FromVersionFive_AddsNativeLayoutStateWithoutMovingItems()
    {
        var layout = new DesktopItemLayoutConfig
        {
            Path = @"C:\Users\name\Desktop\App.lnk",
            ShellIdentity = ShellItemIdentity.FromFileSystemPath(
                @"C:\Users\name\Desktop\App.lnk"),
            MonitorId = "primary",
            X = 321,
            Y = 456,
            Width = 86,
            Height = 100,
            PositionResolved = true
        };
        var config = AppConfig.CreateDefault();
        config.Version = 5;
        config.DesktopItemLayouts.Add(layout);

        var changed = AppConfigMigrator.Migrate(config);

        Assert.True(changed);
        Assert.Equal(8, config.Version);
        Assert.True(config.NativeDesktopLayout.Enabled);
        Assert.False(config.NativeDesktopLayout.InitialImportCompleted);
        Assert.Equal(321, layout.X);
        Assert.Equal(456, layout.Y);
        Assert.False(layout.PositionResolved);
    }

    [Fact]
    public void EnsureNativeLayoutImportBackup_CreatesOneTimeSnapshotWithoutOverwritingIt()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "DesktopBeautifier.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var configPath = Path.Combine(root, "config.json");
        File.WriteAllText(configPath, "original-layout");
        try
        {
            var store = new ConfigStore(configPath);

            Assert.True(store.EnsureNativeLayoutImportBackup());
            File.WriteAllText(configPath, "changed-layout");
            Assert.True(store.EnsureNativeLayoutImportBackup());

            Assert.Equal(
                "original-layout",
                File.ReadAllText(store.NativeLayoutImportBackupPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
